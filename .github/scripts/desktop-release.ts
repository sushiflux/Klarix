// Everything the Windows program's release needs that is pure logic, so the build script, the release job and the publishing gate cannot
// disagree: tag -> channel and pack version, the exact file set of a release, and the checks run before anything is published.
//
//   node .github/scripts/desktop-release.ts pack-version <tag>              JSON: channel, pack version, file names (refuses any other tag shape)
//   node .github/scripts/desktop-release.ts pack-version --local <version.txt>   the same for a local build (channel "dev")
//   node .github/scripts/desktop-release.ts check <folder> <tag> [--local]  the gate: file set, names, hashes, feed (exit 1 with every problem)
//   node .github/scripts/desktop-release.ts verify-upload --remote <assets.json> [--downloaded <folder>] -- <file>...
//                                                                           compares what a draft release holds with the files that were uploaded
//
// The tag -> pack version mapping equals backend/Versioning/PackVersion.cs; both read tests/fixtures/desktop-pack-versions.json in their tests.
//
//   v2026.12.20                 -> channel release, pack 2026.12.20
//   v2026.12.14.0.123-nightly   -> channel nightly, pack 2026.12.14-alpha.0.123
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { closeSync, openSync, readdirSync, readFileSync, readSync, statSync } from 'node:fs'
import { createHash } from 'node:crypto'
import { basename, join } from 'node:path'
import { pathToFileURL } from 'node:url'

export const PACK_ID = 'Klarix'

export type DesktopChannel = 'nightly' | 'release' | 'dev'

export interface PackInfo {
  tag: string
  channel: DesktopChannel
  /** Velopack package version (SemVer 2): three numeric parts, the counters of a nightly in the pre-release label. */
  packVersion: string
  /** The Velopack channel the package is packed under (equals the channel). */
  packageChannel: string
  /** Klarix-Setup-<tag>.exe */
  setup: string
  /** Klarix-Setup-<tag>.exe.sha256 */
  setupHash: string
  /** Klarix-<pack>-<channel>-full.nupkg */
  fullPackage: string
  /** releases.<channel>.json */
  feed: string
  /** The five files of a release folder, sorted. */
  files: string[]
}

// One numeric segment without a leading zero, at most 9 digits (the same rule as ReleaseOffers.Num).
const NUM = '(?:0|[1-9][0-9]{0,8})'
const MONTH = '(?:[1-9]|1[0-2])'
const RE_TAG = new RegExp(`^v([0-9]{4})\\.(${MONTH})\\.(${NUM})(?:\\.(${NUM})\\.(${NUM}))?(?:-(nightly|beta))?$`)
// A local build is named after the five-segment id of version.txt, with the suffix "-dev".
const RE_LOCAL_ID = new RegExp(`^v([0-9]{4})\\.(${MONTH})\\.(${NUM})\\.(${NUM})\\.(${NUM})$`)

function describe(tag: string, channel: DesktopChannel, packVersion: string): PackInfo {
  const setup = `${PACK_ID}-Setup-${tag}.exe`
  const setupHash = `${setup}.sha256`
  const fullPackage = `${PACK_ID}-${packVersion}-${channel}-full.nupkg`
  const feed = `releases.${channel}.json`
  return {
    tag,
    channel,
    packVersion,
    packageChannel: channel,
    setup,
    setupHash,
    fullPackage,
    feed,
    files: [setup, setupHash, fullPackage, feed, 'build-result.json'].sort(),
  }
}

/** The package of a release tag; throws for every tag the Windows program is not built from (beta, a stray suffix or shape). */
export function packInfo(tag: string): PackInfo {
  const m = RE_TAG.exec(tag)
  if (!m) {
    throw new Error(
      `Tag "${tag}" is not a tag the Windows program is built from: expected v<year>.<month>.<commit> (release) or ` +
        `v<year>.<month>.<commit>.<prompts>.<lines>-nightly.`,
    )
  }
  const [, year, month, commit, prompts, lines, suffix] = m
  const fiveSegments = prompts !== undefined
  if (suffix === 'beta') throw new Error(`Tag "${tag}": the Windows program has no Beta channel (only nightly and release).`)
  if (suffix === 'nightly' && fiveSegments) return describe(tag, 'nightly', `${year}.${month}.${commit}-alpha.${prompts}.${lines}`)
  if (suffix === undefined && !fiveSegments) return describe(tag, 'release', `${year}.${month}.${commit}`)
  throw new Error(`Tag "${tag}" does not fit the scheme: a release has three segments and no suffix, a nightly five segments and -nightly.`)
}

/** A local build from the five-segment id of version.txt (line 2): channel "dev", never published. */
export function localPackInfo(versionTxt: string): PackInfo {
  const line2 = (versionTxt.split(/\r?\n/)[1] ?? '').trim()
  const m = RE_LOCAL_ID.exec(line2)
  if (!m) throw new Error(`Line 2 of version.txt ("${line2}") is not a five-segment id (vYYYY.M.C.P.L).`)
  const [, year, month, commit, prompts, lines] = m
  return describe(`${line2}-dev`, 'dev', `${year}.${month}.${commit}-alpha.${prompts}.${lines}`)
}

// ---------------------------------------------------------------- hashing

export function sha256File(path: string): string {
  const hash = createHash('sha256')
  const fd = openSync(path, 'r')
  try {
    const buffer = Buffer.alloc(1 << 20)
    for (;;) {
      const n = readSync(fd, buffer, 0, buffer.length, null)
      if (n === 0) break
      hash.update(buffer.subarray(0, n))
    }
  } finally {
    closeSync(fd)
  }
  return hash.digest('hex')
}

// ---------------------------------------------------------------- the gate

interface FeedAsset {
  PackageId?: unknown
  Version?: unknown
  Type?: unknown
  FileName?: unknown
  SHA1?: unknown
  SHA256?: unknown
  Size?: unknown
}

/**
 * Checks a release folder against the tag and returns every problem (empty = fine). Run before a release exists, so a wrong build can
 * never reach the release page: the file set is exactly the five files, the names come from the tag, build-result.json says the same,
 * the feed lists exactly one full package (nothing else) with the right id, version, file name, size and hashes, and the .sha256 file
 * matches the setup.
 */
export function checkReleaseFolder(dir: string, tag: string, options: { local?: boolean } = {}): string[] {
  const problems: string[] = []
  let info: PackInfo
  try {
    info = options.local ? localFromTag(tag) : packInfo(tag)
  } catch (e) {
    return [(e as Error).message]
  }

  let present: string[]
  try {
    present = readdirSync(dir, { withFileTypes: true }).map((d) => (d.isFile() ? d.name : `${d.name}/`)).sort()
  } catch {
    return [`${dir} cannot be read`]
  }
  for (const name of info.files) if (!present.includes(name)) problems.push(`missing file ${name}`)
  for (const name of present) if (!info.files.includes(name)) problems.push(`unexpected file ${name} (a release holds exactly: ${info.files.join(', ')})`)
  for (const name of info.files) {
    if (present.includes(name) && statSync(join(dir, name)).size === 0) problems.push(`${name} is empty`)
  }

  const read = (name: string): string | undefined => (present.includes(name) ? readFileSync(join(dir, name), 'utf-8') : undefined)

  // build-result.json
  const resultText = read('build-result.json')
  if (resultText !== undefined) {
    try {
      const result = JSON.parse(resultText) as Record<string, unknown>
      const expected: Record<string, string> = { tag: info.tag, channel: info.channel, packVersion: info.packVersion, setup: info.setup }
      for (const [key, value] of Object.entries(expected)) {
        if (result[key] !== value) problems.push(`build-result.json: ${key} is ${JSON.stringify(result[key])}, expected ${JSON.stringify(value)}`)
      }
    } catch {
      problems.push('build-result.json is not valid JSON')
    }
  }

  // setup hash file
  if (present.includes(info.setup) && present.includes(info.setupHash)) {
    const text = read(info.setupHash) ?? ''
    const actual = sha256File(join(dir, info.setup))
    const m = /^([0-9a-f]{64}) {2}(.+?)\r?\n?$/.exec(text)
    if (!m) problems.push(`${info.setupHash} is not "<sha256>  <file name>"`)
    else {
      if (m[2] !== info.setup) problems.push(`${info.setupHash} names ${m[2]}, expected ${info.setup}`)
      if (m[1] !== actual) problems.push(`${info.setupHash} holds ${m[1]} but the setup hashes to ${actual}`)
    }
  }

  // the feed
  const feedText = read(info.feed)
  if (feedText !== undefined) {
    let feed: { Assets?: unknown } | undefined
    try {
      feed = JSON.parse(feedText) as { Assets?: unknown }
    } catch {
      problems.push(`${info.feed} is not valid JSON`)
    }
    if (feed) problems.push(...checkFeed(feed.Assets, info, present.includes(info.fullPackage) ? join(dir, info.fullPackage) : undefined))
  }
  return problems
}

function localFromTag(tag: string): PackInfo {
  const m = /^(v.+)-dev$/.exec(tag)
  if (!m) throw new Error(`Local tag "${tag}" does not end in -dev.`)
  return localPackInfo(`x\n${m[1]}\n`)
}

function checkFeed(assets: unknown, info: PackInfo, nupkgPath: string | undefined): string[] {
  const problems: string[] = []
  if (!Array.isArray(assets)) return [`${info.feed} has no "Assets" list`]
  const list = assets as FeedAsset[]
  const full = list.filter((a) => a.Type === 'Full')
  if (list.length !== 1 || full.length !== 1) {
    problems.push(`${info.feed} must list exactly one asset of type Full and nothing else (found ${list.length}: ${list.map((a) => String(a.Type)).join(', ') || 'none'})`)
  }
  const asset = full[0] ?? list[0]
  if (!asset) return problems
  if (asset.PackageId !== PACK_ID) problems.push(`${info.feed}: PackageId is ${JSON.stringify(asset.PackageId)}, expected "${PACK_ID}"`)
  if (asset.Version !== info.packVersion) problems.push(`${info.feed}: Version is ${JSON.stringify(asset.Version)}, expected "${info.packVersion}"`)
  if (asset.FileName !== info.fullPackage) problems.push(`${info.feed}: FileName is ${JSON.stringify(asset.FileName)}, expected "${info.fullPackage}"`)
  if (nupkgPath) {
    const size = statSync(nupkgPath).size
    if (asset.Size !== size) problems.push(`${info.feed}: Size is ${JSON.stringify(asset.Size)}, the package has ${size} bytes`)
    const sha256 = sha256File(nupkgPath)
    if (typeof asset.SHA256 !== 'string' || asset.SHA256.toLowerCase() !== sha256) problems.push(`${info.feed}: SHA256 does not match the package (${sha256})`)
    if (typeof asset.SHA1 === 'string') {
      const sha1 = createHash('sha1').update(readFileSync(nupkgPath)).digest('hex')
      if (asset.SHA1.toLowerCase() !== sha1) problems.push(`${info.feed}: SHA1 does not match the package (${sha1})`)
    }
  }
  return problems
}

// ---------------------------------------------------------------- the upload check

export interface RemoteAsset {
  name: string
  size: number
  state?: string
  /** "sha256:<hex>" as the GitHub API reports it for an uploaded asset; absent for older uploads. */
  digest?: string | null
}

export interface UploadCheck {
  problems: string[]
  /** Assets whose hash GitHub does not report: their copy has to be downloaded and hashed. */
  needDownload: string[]
}

/**
 * Compares the files that were uploaded to a draft release with what the draft holds: the same names (no more, no fewer), the same sizes,
 * state "uploaded", and the same SHA-256 (from the API digest, or from a downloaded copy where the API has none).
 */
export function compareUpload(local: Array<{ path: string }>, remote: RemoteAsset[], downloadedDir?: string): UploadCheck {
  const problems: string[] = []
  const needDownload: string[] = []
  const names = local.map((f) => basename(f.path))
  const duplicate = names.find((n, i) => names.indexOf(n) !== i)
  if (duplicate) problems.push(`two local files are both called ${duplicate}`)
  for (const n of names) if (!remote.some((r) => r.name === n)) problems.push(`${n} is not on the release`)
  for (const r of remote) if (!names.includes(r.name)) problems.push(`${r.name} is on the release but was not uploaded by this run`)
  for (const file of local) {
    const name = basename(file.path)
    const r = remote.find((x) => x.name === name)
    if (!r) continue
    if (r.state !== undefined && r.state !== 'uploaded') problems.push(`${name} is in state "${r.state}", not "uploaded"`)
    const size = statSync(file.path).size
    if (r.size !== size) problems.push(`${name}: the release has ${r.size} bytes, the file has ${size}`)
    const local256 = sha256File(file.path)
    const digest = typeof r.digest === 'string' ? /^sha256:([0-9a-f]{64})$/i.exec(r.digest) : null
    if (digest) {
      if (digest[1].toLowerCase() !== local256) problems.push(`${name}: the release reports SHA-256 ${digest[1].toLowerCase()}, the file has ${local256}`)
    } else if (downloadedDir) {
      try {
        const got = sha256File(join(downloadedDir, name))
        if (got !== local256) problems.push(`${name}: the downloaded copy has SHA-256 ${got}, the file has ${local256}`)
      } catch {
        needDownload.push(name)
      }
    } else {
      needDownload.push(name)
    }
  }
  return { problems, needDownload }
}

// ---------------------------------------------------------------- command line

function usage(): number {
  console.error(
    'usage: desktop-release.ts pack-version <tag> | pack-version --local <version.txt> | check <folder> <tag> [--local] | ' +
      'verify-upload --remote <assets.json> [--downloaded <folder>] -- <file>...',
  )
  return 2
}

function main(argv: string[]): number {
  const [command, ...rest] = argv
  try {
    if (command === 'pack-version') {
      if (rest[0] === '--local') {
        if (!rest[1]) return usage()
        console.log(JSON.stringify(localPackInfo(readFileSync(rest[1], 'utf-8')), null, 2))
        return 0
      }
      if (!rest[0]) return usage()
      console.log(JSON.stringify(packInfo(rest[0]), null, 2))
      return 0
    }
    if (command === 'check') {
      const [dir, tag, flag] = rest
      if (!dir || !tag || (flag !== undefined && flag !== '--local')) return usage()
      const problems = checkReleaseFolder(dir, tag, { local: flag === '--local' })
      if (problems.length > 0) {
        for (const p of problems) console.error(`::error::Windows program release: ${p}`)
        return 1
      }
      console.log(`OK: ${dir} holds exactly the files of ${tag}, names, hashes and the feed agree.`)
      return 0
    }
    if (command === 'verify-upload') {
      const remoteIndex = rest.indexOf('--remote')
      const separator = rest.indexOf('--')
      if (remoteIndex < 0 || !rest[remoteIndex + 1] || separator < 0) return usage()
      const downloadedIndex = rest.indexOf('--downloaded')
      const downloaded = downloadedIndex >= 0 ? rest[downloadedIndex + 1] : undefined
      const remote = JSON.parse(readFileSync(rest[remoteIndex + 1], 'utf-8')) as RemoteAsset[]
      const files = rest.slice(separator + 1).map((path) => ({ path }))
      const result = compareUpload(files, remote, downloaded)
      for (const p of result.problems) console.error(`::error::Upload check: ${p}`)
      if (result.problems.length > 0) return 1
      if (result.needDownload.length > 0) {
        for (const n of result.needDownload) console.log(`need-download: ${n}`)
        return 3
      }
      console.log(`OK: ${files.length} assets on the release match the uploaded files (names, sizes, SHA-256).`)
      return 0
    }
  } catch (e) {
    console.error(`::error::${(e as Error).message}`)
    return 1
  }
  return usage()
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
