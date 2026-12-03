// Derives everything the release workflow needs from the pushed tag.
//
// Rules implemented here (tag naming and Docker tags per channel):
//   v<year>.<month>.<commit>               -> release, Docker <version> + latest + beta + nightly
//   v<five-segment id>-beta                -> beta,    Docker <id> + beta
//   v<five-segment id>-nightly             -> nightly, Docker <id> + nightly
//   annotated tag message line "platform: <list>" selects the targets, no line or "all" = all.
//   targets with a job: unraid, docker (the images) and windows-desktop (the Windows program: Velopack installer and update packages for
//   the channels nightly and release; a Beta has none). linux has no job. windows-server (the old IIS installer) was removed.
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { readFileSync, appendFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

export type Channel = 'nightly' | 'beta' | 'release'

export interface ReleaseContext {
  tag: string
  channel: Channel
  /** Version without leading "v" and without channel suffix, e.g. 2026.11.12.13.557 or 2026.11.12. */
  version: string
  /** Docker version tag (same as version). */
  dockerVersion: string
  /** All Docker tags, version tag first. */
  dockerTags: string[]
  /** Technical form for file names: tag without leading "v", e.g. 2026.11.12.13.557-beta. */
  fileVersion: string
  prerelease: boolean
  symbol: '' | 'α' | 'β'
  platforms: string[]
  buildImage: boolean
  /** The Windows program (Velopack installer and packages), built by the windows-desktop job. */
  buildDesktop: boolean
  /** Targets named in the tag that this repository has no build for. */
  noJob: string[]
  /** Notes for the run log that do not stop it (a target left out on purpose). */
  warnings: string[]
}

const KNOWN_PLATFORMS = ['unraid', 'docker', 'linux', 'windows-desktop']

/** Targets that existed once and are refused with their own message (the IIS installer was never published). */
const REMOVED_PLATFORMS: Record<string, string> = {
  'windows-server': 'windows-server was removed (2026-12-02); use windows-desktop.',
}

const RE_PRERELEASE = /^v(\d{4}\.(?:[1-9]|1[0-2])\.\d+\.\d+\.\d+)-(nightly|beta)$/
const RE_RELEASE = /^v(\d{4}\.(?:[1-9]|1[0-2])\.\d+)$/

export function parseTag(tag: string): { channel: Channel; version: string } {
  const pre = RE_PRERELEASE.exec(tag)
  if (pre) return { channel: pre[2] as Channel, version: pre[1] }
  const rel = RE_RELEASE.exec(tag)
  if (rel) return { channel: 'release', version: rel[1] }
  throw new Error(
    `Tag "${tag}" does not match the version scheme: expected v<year>.<month>.<commit> (release) ` +
      `or v<year>.<month>.<commit>.<prompts>.<lines>-nightly|-beta. Old -rc<N> tags are history and are not rebuilt.`,
  )
}

export function parsePlatforms(tagMessage: string): string[] {
  const m = /^platform:[ \t]*(.+)$/im.exec(tagMessage)
  if (!m) return ['all']
  const list = m[1]
    .split(',')
    .map((s) => s.trim().toLowerCase())
    .filter((s) => s.length > 0)
  if (list.length === 0) return ['all']
  for (const p of list) {
    if (REMOVED_PLATFORMS[p]) throw new Error(REMOVED_PLATFORMS[p])
    if (p !== 'all' && !KNOWN_PLATFORMS.includes(p)) {
      throw new Error(`Unknown platform "${p}" in the tag message. Known: ${KNOWN_PLATFORMS.join(', ')}, all.`)
    }
  }
  return list.includes('all') ? ['all'] : [...new Set(list)]
}

export function buildContext(tag: string, tagMessage: string): ReleaseContext {
  const { channel, version } = parseTag(tag)
  const platforms = parsePlatforms(tagMessage)
  const all = platforms.includes('all')

  const dockerTags = [version]
  if (channel === 'release') dockerTags.push('latest', 'beta', 'nightly')
  else dockerTags.push(channel)

  const buildImage = all || platforms.includes('unraid') || platforms.includes('docker')
  const warnings: string[] = []
  // The Windows program exists on the channels nightly and release only. "all" on a Beta simply has no desktop part; asking for it by name
  // on a Beta is a mistake that must be seen.
  if (channel === 'beta' && platforms.includes('windows-desktop')) {
    throw new Error('The Windows program has no Beta channel (only nightly and release). Tag it as nightly or release, or leave windows-desktop out.')
  }
  const buildDesktop = (all || platforms.includes('windows-desktop')) && channel !== 'beta'
  if (all && channel === 'beta') warnings.push('A Beta has no Windows program (only nightly and release): the windows-desktop target is left out.')
  const noJob = all ? [] : platforms.filter((p) => p === 'linux')

  if (!buildImage && !buildDesktop) {
    throw new Error(
      `The platform line "${platforms.join(', ')}" selects nothing this repository builds ` +
        `(jobs exist for unraid, docker and windows-desktop).`,
    )
  }

  return {
    tag,
    channel,
    version,
    dockerVersion: version,
    dockerTags,
    fileVersion: tag.slice(1),
    prerelease: channel !== 'release',
    symbol: channel === 'beta' ? 'β' : channel === 'nightly' ? 'α' : '',
    platforms,
    buildImage,
    buildDesktop,
    noJob,
    warnings,
  }
}

export interface VersionFileCheck {
  /** Five-segment id from line 2 of version.txt, without leading "v", or "" if the file is missing. */
  id: string
  error?: string
  warning?: string
}

/** "A tag always carries the version of the commit it sits on." Compares the tag with version.txt. */
export function checkVersionFile(ctx: ReleaseContext, versionTxt: string | null): VersionFileCheck {
  if (versionTxt === null) {
    return { id: '', warning: 'version.txt does not exist yet, tag/version agreement is not checked.' }
  }
  const lines = versionTxt.split(/\r?\n/).map((l) => l.trim().replace(/^v/, ''))
  const line1 = lines[0] ?? ''
  const line2 = lines[1] ?? ''
  if (ctx.channel === 'release') {
    if (line1 !== ctx.version) {
      return { id: line2, error: `Tag ${ctx.tag} does not match line 1 of version.txt (v${line1}).` }
    }
  } else if (line2 !== ctx.version) {
    return { id: line2, error: `Tag ${ctx.tag} does not match line 2 of version.txt (v${line2}).` }
  }
  return { id: line2 }
}

/** Readable version as shown to people: five segments, channel symbol in parentheses, none for a release. */
export function readableVersion(ctx: ReleaseContext, fiveSegmentId: string): string {
  const id = fiveSegmentId || ctx.version
  return ctx.symbol ? `v${id} (${ctx.symbol})` : `v${id}`
}

function readOptional(path: string): string | null {
  try {
    return readFileSync(path, 'utf-8')
  } catch {
    return null
  }
}

function main(argv: string[]): number {
  // usage: node release-context.ts <tag> <message-file|-> <version.txt> [github-output-file]
  const [tag, messageFile, versionFile, outFile] = argv
  if (!tag) {
    console.error('usage: release-context.ts <tag> <message-file|-> <version.txt> [github-output-file]')
    return 2
  }
  const message = messageFile && messageFile !== '-' ? (readOptional(messageFile) ?? '') : ''
  try {
    const ctx = buildContext(tag, message)
    const check = checkVersionFile(ctx, versionFile ? readOptional(versionFile) : null)
    if (check.warning) console.error(`::warning::${check.warning}`)
    if (check.error) {
      console.error(`::error::${check.error}`)
      return 1
    }
    const lines = [
      `channel=${ctx.channel}`,
      `version=${ctx.version}`,
      `docker_tags=${ctx.dockerTags.join(',')}`,
      `file_version=${ctx.fileVersion}`,
      `prerelease=${ctx.prerelease}`,
      `symbol=${ctx.symbol}`,
      `readable=${readableVersion(ctx, check.id)}`,
      `five_segment_id=${check.id}`,
      `platforms=${ctx.platforms.join(',')}`,
      `build_image=${ctx.buildImage}`,
      `build_desktop=${ctx.buildDesktop}`,
      `no_job=${ctx.noJob.join(',')}`,
    ]
    for (const t of ctx.noJob) console.error(`::warning::No job for platform "${t}" in this repository, skipped.`)
    for (const w of ctx.warnings) console.error(`::warning::${w}`)
    if (outFile) appendFileSync(outFile, lines.join('\n') + '\n')
    else console.log(lines.join('\n'))
    return 0
  } catch (e) {
    console.error(`::error::${(e as Error).message}`)
    return 1
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
