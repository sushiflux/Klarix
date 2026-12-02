// Collects the source code that the GPL, LGPL and MPL licences require next to the binaries of a container image, and packs it into one
// archive with an index (SOURCES.md). The release workflow publishes the archive as an asset of the GitHub release of the same tag.
//
//   node scripts/notices/collect-sources.ts --image <ref> --name <asset name> --tag <release tag> --out <dir>
//        [--platform linux/amd64 --platform linux/arm64] [--go <path in image>=<licence table .tsv>] [--work <dir>]
//
// What it does, for every platform of the image (the packages are read from the image without starting it):
//   - Alpine images (/lib/apk/db/installed): every package whose licence names GPL, LGPL, AGPL or MPL. The build recipe (APKBUILD, patches)
//     comes from the Alpine aports repository (read-only mirror on GitHub, fetched with git) at the exact commit recorded in the package database; the source archives are fetched with
//     Alpine's own "abuild fetch verify" (distfiles mirror, then upstream) and checked against the sha512 sums of the APKBUILD.
//   - Debian and Ubuntu images (/var/lib/dpkg/status): every package whose /usr/share/doc/<package>/copyright names GPL, LGPL, AGPL or MPL
//     (a package without a copyright file counts as covered). The source package comes from "apt-get source --download-only <name>=<version>"
//     with deb-src enabled, run inside the image itself, so it is the release the image is built on. A version that left the archive is
//     fetched from Launchpad and checked against the checksums of its .dsc.
//   - Go binaries (--go): every module whose licence in the given table is GPL, LGPL, AGPL or MPL, in the version the binary was built with
//     (Go build information), from the Go module proxy, checked against the module hash recorded in the binary.
//   - NuGet packages (--nuget): the packages of the application's .deps.json under a prefix (libfintx.*, LGPL). The commit that a package was built from is
//     named by its own .nuspec; the assembly in the image must be byte-identical to the one in the package on nuget.org, and the tarball of that
//     commit must name the same commit in its git header.
// Every missing source, mismatching checksum or unlisted Go module fails the run: there must be no silent gap in a release.
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { basename, dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { gunzipSync, inflateRawSync } from 'node:zlib'

// ---------------------------------------------------------------- parsers (pure, unit-tested)

export interface ApkPackage {
  name: string
  version: string
  license: string
  origin: string
  commit: string
  url: string
}

export interface DebPackage {
  name: string
  version: string
  source: string
  sourceVersion: string
  arch: string
}

/** The records of /lib/apk/db/installed: one block per package, one "<letter>:<value>" line per field. */
export function parseApkInstalled(text: string): ApkPackage[] {
  const out: ApkPackage[] = []
  for (const block of text.replace(/\r\n/g, '\n').split(/\n\n+/)) {
    const f = new Map<string, string>()
    for (const line of block.split('\n')) {
      const m = /^([A-Za-z]):(.*)$/.exec(line)
      if (m && !f.has(m[1])) f.set(m[1], m[2])
    }
    const name = f.get('P')
    if (!name) continue
    out.push({
      name,
      version: f.get('V') ?? '',
      license: f.get('L') ?? '',
      origin: f.get('o') || name,
      commit: f.get('c') ?? '',
      url: f.get('U') ?? '',
    })
  }
  return out
}

/** The installed packages of /var/lib/dpkg/status; the source package defaults to the binary package. */
export function parseDpkgStatus(text: string): DebPackage[] {
  const out: DebPackage[] = []
  for (const block of text.replace(/\r\n/g, '\n').split(/\n\n+/)) {
    const f = new Map<string, string>()
    for (const line of block.split('\n')) {
      const m = /^([A-Za-z-]+):\s*(.*)$/.exec(line) // continuation lines start with a blank and are skipped
      if (m && !f.has(m[1])) f.set(m[1], m[2].trim())
    }
    const name = f.get('Package')
    if (!name || !/\binstalled$/.test(f.get('Status') ?? '') || /not-installed|config-files/.test(f.get('Status') ?? '')) continue
    const version = f.get('Version') ?? ''
    const src = /^(\S+)(?:\s+\(([^)]+)\))?$/.exec(f.get('Source') ?? '')
    out.push({ name, version, source: src ? src[1] : name, sourceVersion: src?.[2] ?? version, arch: f.get('Architecture') ?? '' })
  }
  return out
}

/** A package without any licence entry counts as covered: its licence cannot be shown to be free of the GNU licences. */
export const apkNeedsSource = (p: { license: string }): boolean => p.license.trim() === '' || isCopyleftLicense(p.license)

/** True when an SPDX-like licence expression names the GNU licences or the MPL. */
export function isCopyleftLicense(expression: string): boolean {
  return /\b(AGPL|LGPL|GPL|MPL)\b/i.test(expression)
}

/**
 * The copyleft licences a Debian copyright file names: the ids it spells out (GPL-2+, LGPL-2.1, MPL-2.0) and the licence names it
 * only writes in words. An empty list means the file names none of them. A hit in a sentence about compatibility counts, too: the
 * check errs on the side of shipping one source package too many.
 */
export function debCopyleft(copyright: string): string[] {
  const found = new Set<string>()
  for (const m of copyright.matchAll(/\b(?:AGPL|LGPL|GPL|MPL)-\d[\w.+-]*/g)) found.add(m[0].replace(/[.-]+$/, ''))
  if (found.size === 0) {
    if (/Lesser General Public License|Library General Public License/i.test(copyright)) found.add('LGPL')
    if (/Affero General Public License/i.test(copyright)) found.add('AGPL')
    if (/General Public License/i.test(copyright.replace(/(Lesser|Library|Affero) General Public License/gi, ''))) found.add('GPL')
    if (/Mozilla Public License/i.test(copyright)) found.add('MPL')
    if (found.size === 0 && /\b(AGPL|LGPL|GPL|MPL)\b/.test(copyright)) found.add('GPL/LGPL/MPL (named)')
  }
  return [...found].sort()
}

export interface GoModule {
  path: string
  version: string
  /** h1: hash of the module zip as recorded in the binary. */
  sum: string
}

const GO_BUILDINFO_MAGIC = Buffer.from('\xff Go buildinf:', 'latin1')
const GO_MODINFO_START = Buffer.from('3077af0c9274080241e1c107e6d618e6', 'hex')

/** The modules a Go binary was built with (the dependency lines of its embedded build information, like "go version -m"). */
export function parseGoBuildInfo(binary: Buffer): { main: string; modules: GoModule[] } {
  let at = -1
  for (let i = binary.indexOf(GO_BUILDINFO_MAGIC); i >= 0; i = binary.indexOf(GO_BUILDINFO_MAGIC, i + 1)) {
    if (i % 16 === 0) {
      at = i
      break
    }
  }
  if (at < 0) throw new Error('no Go build information in the binary')
  const flags = binary[at + 15]
  if ((flags & 2) === 0) throw new Error('Go build information with pointers instead of inline strings (Go before 1.18) is not supported')
  let pos = at + 32
  const readString = (): Buffer => {
    let len = 0
    let shift = 0
    for (;;) {
      const b = binary[pos++]
      len += (b & 0x7f) * 2 ** shift
      if ((b & 0x80) === 0) break
      shift += 7
    }
    const s = binary.subarray(pos, pos + len)
    pos += len
    return s
  }
  readString() // Go version
  let mod = readString()
  if (mod.length > 32 && mod.subarray(0, 16).equals(GO_MODINFO_START)) mod = mod.subarray(16, mod.length - 16)
  const modules: GoModule[] = []
  let main = ''
  let last: GoModule | undefined
  for (const line of mod.toString('utf-8').split('\n')) {
    const cols = line.split('\t')
    if (cols[0] === 'path') main = cols[1] ?? ''
    else if (cols[0] === 'dep') {
      last = { path: cols[1], version: cols[2], sum: cols[3] ?? '' }
      modules.push(last)
    } else if (cols[0] === '=>' && last) {
      // a replacement: the module that is really in the binary
      last.path = cols[1]
      last.version = cols[2] ?? ''
      last.sum = cols[3] ?? ''
    }
  }
  return { main, modules }
}

/** The files of a zip archive (deflate or stored, no zip64): name and content. */
export function readZip(zip: Buffer): Map<string, Buffer> {
  let eocd = -1
  for (let i = zip.length - 22; i >= Math.max(0, zip.length - 65557); i--) {
    if (zip.readUInt32LE(i) === 0x06054b50) {
      eocd = i
      break
    }
  }
  if (eocd < 0) throw new Error('not a zip archive')
  const count = zip.readUInt16LE(eocd + 10)
  let p = zip.readUInt32LE(eocd + 16)
  const files = new Map<string, Buffer>()
  for (let n = 0; n < count; n++) {
    if (zip.readUInt32LE(p) !== 0x02014b50) throw new Error('broken zip central directory')
    const method = zip.readUInt16LE(p + 10)
    const compressed = zip.readUInt32LE(p + 20)
    const nameLen = zip.readUInt16LE(p + 28)
    const extraLen = zip.readUInt16LE(p + 30)
    const commentLen = zip.readUInt16LE(p + 32)
    const local = zip.readUInt32LE(p + 42)
    const name = zip.subarray(p + 46, p + 46 + nameLen).toString('utf-8')
    p += 46 + nameLen + extraLen + commentLen
    if (name.endsWith('/')) continue
    const dataAt = local + 30 + zip.readUInt16LE(local + 26) + zip.readUInt16LE(local + 28)
    const data = zip.subarray(dataAt, dataAt + compressed)
    files.set(name, method === 0 ? data : inflateRawSync(data))
  }
  return files
}

/** The h1: hash of a Go module zip (golang.org/x/mod/sumdb/dirhash, Hash1), as recorded in go.sum and in the binaries. */
export function goModuleHash(zip: Buffer): string {
  const files = readZip(zip)
  const summary = [...files.keys()]
    .sort()
    .map((name) => `${createHash('sha256').update(files.get(name)!).digest('hex')}  ${name}\n`)
    .join('')
  return 'h1:' + createHash('sha256').update(summary).digest('base64')
}

/** The module proxy path: upper-case letters are written as "!" and the lower-case letter. */
export function goProxyEscape(path: string): string {
  return path.replace(/[A-Z]/g, (c) => '!' + c.toLowerCase())
}

/** The Checksums-Sha256 entries of a Debian .dsc: file name to hash. */
export function parseDscSha256(dsc: string): Map<string, string> {
  const out = new Map<string, string>()
  const m = /^Checksums-Sha256:\s*\n((?:[ \t]+\S+[ \t]+\d+[ \t]+\S+\n?)+)/m.exec(dsc.replace(/\r\n/g, '\n'))
  for (const line of (m?.[1] ?? '').split('\n')) {
    const c = line.trim().split(/\s+/)
    if (c.length === 3) out.set(c[2], c[0])
  }
  return out
}

/** The licence table of a Go binary (updater/licenses/go-modules-*.tsv: module, version, licence id, file). */
export function parseGoLicenseTable(tsv: string): Map<string, { version: string; licenses: string[] }> {
  const out = new Map<string, { version: string; licenses: string[] }>()
  for (const line of tsv.replace(/\r\n/g, '\n').split('\n')) {
    const [module, version, id] = line.split('\t')
    if (!module || !version || !id) continue
    const e = out.get(module) ?? { version, licenses: [] }
    if (id !== 'NOTICE') e.licenses.push(id)
    out.set(module, e)
  }
  return out
}

export interface NugetPackage {
  id: string
  version: string
  /** Path of the assembly inside the package (lib/net10.0/x.dll), as the runtime target of the deps.json names it. */
  asset: string
  /** File name next to the deps.json in the image. */
  localPath: string
}

/** The NuGet packages of an application's .deps.json whose id starts with a prefix, with the assembly each one ships. */
export function parseDepsPackages(deps: string, prefix: string): NugetPackage[] {
  const json = JSON.parse(deps) as {
    targets?: Record<string, Record<string, { runtime?: Record<string, { localPath?: string }> }>>
    libraries?: Record<string, { type?: string }>
  }
  const target = Object.values(json.targets ?? {})[0] ?? {}
  const out: NugetPackage[] = []
  for (const [key, lib] of Object.entries(json.libraries ?? {})) {
    if (lib.type !== 'package' || !key.toLowerCase().startsWith(prefix.toLowerCase())) continue
    const [id, version] = key.split('/')
    for (const [asset, info] of Object.entries(target[key]?.runtime ?? {})) out.push({ id, version, asset, localPath: info.localPath ?? basename(asset) })
  }
  return out
}

/** The git repository, commit and licence a .nuspec records (the commit the package was built from). */
export function parseNuspecRepository(nuspec: string): { url: string; commit: string; license: string } {
  const text = nuspec.replace(/\r?\n/g, ' ')
  const repo = /<repository\b([^>]*)>/.exec(text)?.[1] ?? ''
  const attr = (n: string) => new RegExp('\\b' + n + '="([^"]*)"').exec(repo)?.[1] ?? ''
  return { url: attr('url'), commit: attr('commit'), license: /<license\b[^>]*>\s*([^<]*)<\/license>/.exec(text)?.[1]?.trim() ?? '' }
}

/** True when a gzip-compressed "git archive" tarball names the commit in its pax header (git writes it there). */
export function tarballIsCommit(tgz: Buffer, commit: string): boolean {
  return gunzipSync(tgz).subarray(0, 1024).toString('latin1').includes('comment=' + commit)
}

// ---------------------------------------------------------------- shared helpers

export const sha256 = (data: Buffer | string): string => createHash('sha256').update(data).digest('hex')

/** One file of the archive. */
export interface SourceFile {
  /** Path inside the archive folder, with forward slashes. */
  path: string
  sha256: string
  size: number
  /** Where the file came from. */
  origin: string
}

/** One source package (or module) shipped in the archive. */
export interface SourceEntry {
  kind: 'alpine' | 'debian' | 'go' | 'nuget'
  /** Source package name (aports origin, Debian source package, Go module). */
  source: string
  version: string
  /** Installed binary packages (or "docker", "docker-compose" for Go modules, NuGet package ids) built from it. */
  installed: string[]
  license: string
  /** Page that names the recipe and the version. */
  page: string
  /** How the files were obtained and checked. */
  how: string
  files: SourceFile[]
}

function log(msg: string): void {
  console.log(msg)
}

function fail(msg: string): never {
  throw new Error(msg)
}

/**
 * The curl arguments of one download. https only, also after a redirect (--proto, --proto-redir): the build recipes, the .dsc files
 * and the git tarballs are the trust roots of the checks above, so a redirect must never move them to plain http. Refused for a URL that
 * is not https.
 */
export function curlArgs(url: string, file: string): string[] {
  if (!url.startsWith('https://')) fail(`${url}: only https downloads are allowed`)
  return ['-sSL', '--proto', '=https', '--proto-redir', '=https', '-A', 'klarix-source-collector', '--connect-timeout', '30', '--max-time', '1800',
    '-o', file, '-w', '%{http_code}', url]
}

/**
 * Downloads a URL with curl (Node's own fetch is refused by some hosts, e.g. with HTTP 406). Retries transient failures; a
 * missing file (404, 410) fails at once with "HTTP 404" in the message.
 */
async function download(url: string, attempts = 5): Promise<Buffer> {
  const dir = mkdtempSync(join(tmpdir(), 'klarix-dl-'))
  const file = join(dir, 'data')
  let last = ''
  try {
    for (let i = 1; i <= attempts; i++) {
      const r = spawnSync('curl', curlArgs(url, file), { encoding: 'utf-8' })
      const code = (r.stdout ?? '').trim()
      if (r.status === 0 && code === '200') return readFileSync(file)
      last = r.status === 0 ? `HTTP ${code}` : `curl exit ${r.status}: ${(r.stderr ?? '').trim()}`
      if (code === '404' || code === '410') break
      if (i < attempts) await new Promise((res) => setTimeout(res, 2000 * i))
    }
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
  return fail(`${url}: ${last}`)
}

function run(cmd: string, args: string[], opts: { cwd?: string; input?: string | Buffer; allowFail?: boolean } = {}): { code: number; out: string; err: string } {
  const r = spawnSync(cmd, args, {
    cwd: opts.cwd,
    input: opts.input,
    encoding: 'utf-8',
    maxBuffer: 512 * 1024 * 1024,
    stdio: 'pipe',
  })
  if (r.error) fail(`${cmd}: ${r.error.message}`)
  const code = r.status ?? 1
  if (code !== 0 && !opts.allowFail) fail(`${cmd} ${args.slice(0, 4).join(' ')} failed (exit ${code}): ${(r.stderr ?? '').toString().trim().slice(-3000)}`)
  return { code, out: r.stdout ?? '', err: r.stderr ?? '' }
}

const hostPath = (p: string): string => resolve(p).replace(/\\/g, '/')

function listFiles(dir: string, prefix = ''): string[] {
  const out: string[] = []
  for (const e of readdirSync(join(dir, prefix), { withFileTypes: true })) {
    const rel = prefix ? `${prefix}/${e.name}` : e.name
    if (e.isDirectory()) out.push(...listFiles(dir, rel))
    else if (e.isFile()) out.push(rel)
  }
  return out.sort()
}

/** Copies a file into the archive folder and records it. */
function addFile(root: string, rel: string, from: string | Buffer, origin: string): SourceFile {
  const to = join(root, rel)
  mkdirSync(dirname(to), { recursive: true })
  const data = typeof from === 'string' ? readFileSync(from) : from
  writeFileSync(to, data)
  return { path: rel, sha256: sha256(data), size: data.length, origin }
}

const safeName = (s: string): string => s.replace(/[^A-Za-z0-9._+~-]/g, '_')

// ---------------------------------------------------------------- reading an image without starting it

interface PlatformImage {
  platform: string
  ref: string
}

/** The reference of each platform's own manifest (a multi-arch reference is resolved so that each platform is pulled by its digest). */
function platformRefs(image: string, platforms: string[]): PlatformImage[] {
  const raw = run('docker', ['buildx', 'imagetools', 'inspect', '--raw', image], { allowFail: true })
  let index: { manifests?: Array<{ digest: string; platform?: { os: string; architecture: string; variant?: string } }> } = {}
  try {
    index = JSON.parse(raw.out)
  } catch {
    // a single-platform image of the local engine: use the reference itself
  }
  // repository of the reference: without digest and without a tag (a colon after the last slash is a tag)
  const noDigest = image.split('@')[0]
  const repo = noDigest.replace(/:[^/:]+$/, '')
  return platforms.map((platform) => {
    const [os, arch] = platform.split('/')
    const m = index.manifests?.find((x) => x.platform?.os === os && x.platform?.architecture === arch)
    if (index.manifests && !m) fail(`${image} has no manifest for ${platform}`)
    return { platform, ref: m ? `${repo}@${m.digest}` : image }
  })
}

/** Runs a function with a created (never started) container of an image; the container is always removed. */
function withContainer<T>(p: PlatformImage, fn: (cp: (src: string, dest: string) => boolean) => T): T {
  const created = run('docker', ['create', '--platform', p.platform, p.ref])
  const id = created.out.trim().split('\n').pop()!.trim()
  try {
    return fn((src, dest) => run('docker', ['cp', `${id}:${src}`, dest], { allowFail: true }).code === 0)
  } finally {
    run('docker', ['rm', '-f', id], { allowFail: true })
  }
}

// ---------------------------------------------------------------- Alpine

/** Read-only mirror of the Alpine build recipes (gitlab.alpinelinux.org refuses automated downloads from cloud runners). */
const APORTS_MIRROR = 'https://github.com/alpinelinux/aports.git'

/** git arguments for the bare recipe repository; line endings stay as stored (git archive would otherwise convert them on Windows). */
export function aportsGitArgs(gitDir: string, args: string[]): string[] {
  return ['-c', 'core.autocrlf=false', '-c', 'core.eol=lf', '--git-dir', gitDir, ...args]
}

function checkCommit(commit: string): void {
  if (!/^[0-9a-f]{40}$/.test(commit)) fail(`${commit}: not a full git commit id`)
}

/** Fetches one build commit, shallow and without file contents (they are loaded on demand when the recipe folder is archived). */
export function aportsFetchArgs(commit: string): string[] {
  checkCommit(commit)
  return ['fetch', '-q', '--depth', '1', '--filter=blob:none', 'origin', commit]
}

/** Packs the recipe folder <repo>/<origin> of a commit into a tar file; the paths in it start with "<repo>/<origin>/". */
export function aportsArchiveArgs(commit: string, repo: string, origin: string, file: string): string[] {
  checkCommit(commit)
  if (!/^[a-z0-9][a-z0-9._+-]*$/.test(origin)) fail(`${origin}: not a valid aports origin name`)
  return ['archive', '--format=tar', '-o', file, commit, `${repo}/${origin}`]
}

const APK_DB = '/lib/apk/db/installed'

interface AlpineGroup {
  origin: string
  version: string
  commit: string
  installed: string[]
  license: string
}

async function collectAlpine(packages: ApkPackage[], image: PlatformImage, work: string, root: string, release: string): Promise<SourceEntry[]> {
  const groups = new Map<string, AlpineGroup>()
  for (const p of packages.filter(apkNeedsSource)) {
    if (!p.commit) fail(`${p.name} ${p.version}: the package database has no build commit (c:), the recipe cannot be found`)
    const key = `${p.origin}@${p.version}`
    const g = groups.get(key) ?? { origin: p.origin, version: p.version, commit: p.commit, installed: [], license: p.license }
    if (g.commit !== p.commit) fail(`${key}: the packages of one origin carry different build commits (${g.commit}, ${p.commit})`)
    g.installed.push(p.name)
    if (!g.license.split(/\s+AND\s+|\s+OR\s+/).includes(p.license)) g.license += ` | ${p.license}`
    groups.set(key, g)
  }
  if (groups.size === 0) return []

  const aports = join(work, 'aports')
  const originalFiles = new Map<string, string[]>()
  const repoOf = new Map<string, string>()
  // One bare repository for all recipes; every build commit is fetched on its own (shallow, without file contents), the recipe folder is
  // then read from it. Git checks every object against the commit id from the package database.
  const gitDir = join(work, 'aports.git')
  run('git', ['init', '-q', '--bare', gitDir])
  run('git', aportsGitArgs(gitDir, ['remote', 'add', 'origin', APORTS_MIRROR]))
  const fetched = new Set<string>()
  for (const g of groups.values()) {
    const dir = join(aports, g.origin)
    mkdirSync(dir, { recursive: true })
    let last = ''
    for (let i = 1; i <= 4 && !fetched.has(g.commit); i++) {
      const r = run('git', aportsGitArgs(gitDir, aportsFetchArgs(g.commit)), { allowFail: true })
      if (r.code === 0) fetched.add(g.commit)
      else {
        last = r.err.trim().slice(-500)
        if (i < 4) await new Promise((res) => setTimeout(res, 2000 * i))
      }
    }
    if (!fetched.has(g.commit)) fail(`${g.origin}: the aports commit ${g.commit} could not be fetched from ${APORTS_MIRROR}: ${last}`)
    let found = false
    for (const repo of ['main', 'community']) {
      if (run('git', aportsGitArgs(gitDir, ['cat-file', '-e', `${g.commit}:${repo}/${g.origin}/APKBUILD`]), { allowFail: true }).code !== 0) continue
      run('git', aportsGitArgs(gitDir, aportsArchiveArgs(g.commit, repo, g.origin, join(work, 'aports.tar'))))
      run('tar', ['-xf', 'aports.tar', '--strip-components=2', '-C', `aports/${g.origin}`], { cwd: work })
      found = existsSync(join(dir, 'APKBUILD'))
      if (found) {
        repoOf.set(g.origin, repo)
        break
      }
    }
    if (!found) fail(`${g.origin}: no APKBUILD at the aports commit ${g.commit} (main, community)`)
    originalFiles.set(g.origin, listFiles(dir))
    log(`  aports ${repoOf.get(g.origin)}/${g.origin} @ ${g.commit.slice(0, 12)}: ${originalFiles.get(g.origin)!.length} files`)
  }

  // One run inside the image itself (the Alpine release of the image, nothing else is trusted): abuild fetches the source archives
  // from the distfiles mirror of the release (upstream as fallback) and compares them with the sha512 sums of the APKBUILD.
  const script = [
    'set -eu',
    'apk add --no-cache abuild >/dev/null',
    'cd /work/aports',
    'for d in */; do',
    '  name="${d%/}"',
    '  mkdir -p "/work/dist/$name"',
    '  ( cd "/work/aports/$name" && SRCDEST="/work/dist/$name" DISTFILES_MIRROR="$MIRROR" abuild -F fetch verify )',
    '  ( set +eu; cd "/work/aports/$name"; . ./APKBUILD >/dev/null 2>&1; echo "KLARIX-VERSION $name $pkgver-r$pkgrel"; for s in $source; do echo "KLARIX-SOURCE $name $s"; done )',
    'done',
    '[ -z "${HOST_UID:-}" ] || chown -R "$HOST_UID:$HOST_GID" /work',
  ].join('\n')
  const env = ['-e', `MIRROR=https://distfiles.alpinelinux.org/distfiles/v${release}`]
  if (typeof process.getuid === 'function') env.push('-e', `HOST_UID=${process.getuid()}`, '-e', `HOST_GID=${process.getgid!()}`)
  log(`  abuild fetch verify in the image (${groups.size} recipes) ...`)
  const res = run('docker', ['run', '--rm', '--platform', image.platform, '--user', '0', '--entrypoint', 'sh', ...env, '-v', `${hostPath(work)}:/work`, image.ref, '-c', script])

  const versions = new Map<string, string>()
  const sources = new Map<string, Map<string, string>>()
  for (const line of res.out.split('\n')) {
    const v = /^KLARIX-VERSION (\S+) (.*)$/.exec(line)
    if (v) versions.set(v[1], v[2].trim())
    const s = /^KLARIX-SOURCE (\S+) (.*)$/.exec(line)
    if (s) {
      const entry = s[2].trim()
      const named = /^([^:]+)::(\S+)$/.exec(entry)
      const url = named ? named[2] : entry
      const file = named ? named[1] : basename(url.split('?')[0])
      const map = sources.get(s[1]) ?? new Map<string, string>()
      if (/^[a-z]+:\/\//.test(url)) map.set(file, url)
      sources.set(s[1], map)
    }
  }

  const entries: SourceEntry[] = []
  for (const g of groups.values()) {
    const recipeVersion = versions.get(g.origin)
    if (recipeVersion !== g.version) fail(`${g.origin}: the APKBUILD at the commit is version ${recipeVersion ?? '(unknown)'}, the image has ${g.version}`)
    const repo = repoOf.get(g.origin)!
    const folder = `alpine/${safeName(g.origin)}-${safeName(g.version)}`
    const files: SourceFile[] = []
    for (const f of originalFiles.get(g.origin)!) {
      files.push(addFile(root, `${folder}/recipe/${f}`, join(aports, g.origin, f), `aports ${repo}/${g.origin} at ${g.commit}`))
    }
    const distDir = join(work, 'dist', g.origin)
    const dist = existsSync(distDir) ? listFiles(distDir) : []
    for (const f of dist) {
      const upstream = sources.get(g.origin)?.get(f)
      files.push(addFile(root, `${folder}/${f}`, join(distDir, f), upstream ? `${upstream} (distfiles mirror or upstream)` : 'Alpine distfiles mirror'))
    }
    entries.push({
      kind: 'alpine',
      source: g.origin,
      version: g.version,
      installed: g.installed,
      license: g.license,
      page: `https://gitlab.alpinelinux.org/alpine/aports/-/tree/${g.commit}/${repo}/${g.origin}`,
      how: 'APKBUILD and patches from aports at the build commit of the package; source archives checked against the sha512 sums of the APKBUILD (abuild verify)',
      files,
    })
  }
  return entries
}

// ---------------------------------------------------------------- Debian and Ubuntu

interface DebGroup {
  source: string
  version: string
  installed: string[]
  license: string[]
}

/** Fallback for a source version that left the archive: Launchpad keeps every published source package. */
async function launchpadSource(source: string, version: string): Promise<Array<{ name: string; data: Buffer; url: string }>> {
  const q = `https://api.launchpad.net/devel/ubuntu/+archive/primary?ws.op=getPublishedSources&source_name=${encodeURIComponent(source)}&version=${encodeURIComponent(version)}&exact_match=true`
  const list = JSON.parse((await download(q)).toString('utf-8')) as { entries?: Array<{ self_link: string }> }
  const self = list.entries?.[0]?.self_link
  if (!self) fail(`${source} ${version}: not in the Ubuntu archive and not on Launchpad`)
  const urls = JSON.parse((await download(`${self}?ws.op=sourceFileUrls`)).toString('utf-8')) as string[]
  if (!Array.isArray(urls) || urls.length === 0) fail(`${source} ${version}: Launchpad lists no source files`)
  const files: Array<{ name: string; data: Buffer; url: string }> = []
  for (const url of urls) files.push({ name: decodeURIComponent(basename(url)), data: await download(url), url })
  const dsc = files.find((f) => f.name.endsWith('.dsc'))
  if (!dsc) fail(`${source} ${version}: Launchpad lists no .dsc`)
  const sums = parseDscSha256(dsc.data.toString('utf-8'))
  for (const f of files) {
    if (f === dsc) continue
    const want = sums.get(f.name)
    if (!want) fail(`${source} ${version}: ${f.name} is not in the checksums of the .dsc`)
    if (sha256(f.data) !== want) fail(`${source} ${version}: ${f.name} does not match the checksum of the .dsc`)
  }
  for (const name of sums.keys()) if (!files.some((f) => f.name === name)) fail(`${source} ${version}: ${name} of the .dsc was not delivered`)
  return files
}

async function collectDebian(packages: DebPackage[], copyrights: Map<string, string[]>, image: PlatformImage, work: string, root: string): Promise<SourceEntry[]> {
  const groups = new Map<string, DebGroup>()
  for (const p of packages) {
    const licenses = copyrights.get(`${p.name}@${p.version}`)
    if (licenses === undefined || licenses.length === 0) continue
    const key = `${p.source}@${p.sourceVersion}`
    const g = groups.get(key) ?? { source: p.source, version: p.sourceVersion, installed: [], license: [] }
    if (!g.installed.includes(p.name)) g.installed.push(p.name)
    for (const l of licenses) if (!g.license.includes(l)) g.license.push(l)
    groups.set(key, g)
  }
  if (groups.size === 0) return []

  const list = [...groups.values()]
  mkdirSync(join(work, 'debian'), { recursive: true })
  writeFileSync(join(work, 'debian-list.txt'), list.map((g, i) => `d${i} ${g.source} ${g.version}`).join('\n') + '\n')
  const script = [
    'set -eu',
    'export DEBIAN_FRONTEND=noninteractive',
    '[ ! -f /etc/apt/sources.list.d/ubuntu.sources ] || sed -i "s/^Types: deb\\$/Types: deb deb-src/" /etc/apt/sources.list.d/ubuntu.sources',
    '[ ! -f /etc/apt/sources.list.d/debian.sources ] || sed -i "s/^Types: deb\\$/Types: deb deb-src/" /etc/apt/sources.list.d/debian.sources',
    '[ ! -f /etc/apt/sources.list ] || { grep "^deb " /etc/apt/sources.list | sed "s/^deb /deb-src /" >> /etc/apt/sources.list || true; }',
    'apt-get update -qq >/dev/null',
    'cd /work/debian',
    'while read -r dir name version; do',
    '  mkdir -p "$dir"',
    '  if ( cd "$dir" && apt-get source --download-only "$name=$version" >/dev/null 2>"/work/debian/$dir.log" ); then echo "KLARIX-OK $dir"; else echo "KLARIX-MISSING $dir"; fi',
    'done < /work/debian-list.txt',
    '[ -z "${HOST_UID:-}" ] || chown -R "$HOST_UID:$HOST_GID" /work',
  ].join('\n')
  const env: string[] = []
  if (typeof process.getuid === 'function') env.push('-e', `HOST_UID=${process.getuid()}`, '-e', `HOST_GID=${process.getgid!()}`)
  log(`  apt-get source in the image (${list.length} source packages) ...`)
  const res = run('docker', ['run', '--rm', '--platform', image.platform, '--user', '0', '--entrypoint', 'sh', ...env, '-v', `${hostPath(work)}:/work`, image.ref, '-c', script])
  const status = new Map<string, string>()
  for (const line of res.out.split('\n')) {
    const m = /^KLARIX-(OK|MISSING) (\S+)$/.exec(line)
    if (m) status.set(m[2], m[1])
  }

  const entries: SourceEntry[] = []
  for (let i = 0; i < list.length; i++) {
    const g = list[i]
    const folder = `debian/${safeName(g.source)}_${safeName(g.version)}`
    const files: SourceFile[] = []
    let how = 'apt-get source --download-only inside the image (files verified by apt against the signed Sources index of the Ubuntu archive)'
    const dir = join(work, 'debian', `d${i}`)
    const downloaded = status.get(`d${i}`) === 'OK' && existsSync(dir) ? listFiles(dir) : []
    if (downloaded.length > 0 && downloaded.some((f) => f.endsWith('.dsc'))) {
      for (const f of downloaded) files.push(addFile(root, `${folder}/${f}`, join(dir, f), `Ubuntu archive (apt-get source ${g.source}=${g.version})`))
    } else {
      const why = existsSync(join(work, 'debian', `d${i}.log`)) ? readFileSync(join(work, 'debian', `d${i}.log`), 'utf-8').trim().split('\n').slice(-2).join(' ') : ''
      log(`  ${g.source} ${g.version} is not in the archive any more (${why}); trying Launchpad`)
      for (const f of await launchpadSource(g.source, g.version)) files.push(addFile(root, `${folder}/${f.name}`, f.data, f.url))
      how = 'Launchpad (the version left the archive); files other than the .dsc checked against the Checksums-Sha256 of the .dsc'
    }
    entries.push({
      kind: 'debian',
      source: g.source,
      version: g.version,
      installed: g.installed,
      license: g.license.join(', '),
      page: `https://launchpad.net/ubuntu/+source/${g.source}/${g.version}`,
      how,
      files,
    })
  }
  return entries
}

// ---------------------------------------------------------------- Go modules

async function collectGo(binary: Buffer, binaryName: string, table: Map<string, { version: string; licenses: string[] }>, root: string): Promise<SourceEntry[]> {
  let { modules } = parseGoBuildInfo(binary)
  // A binary built from a vendored source tree (the Docker CLI) names no modules in its build information; the licence table, made
  // from the vendor list of the same source tag, is then the only list there is, and the module hash cannot be compared.
  const vendored = modules.length === 0
  if (vendored) modules = [...table.entries()].map(([path, e]) => ({ path, version: e.version, sum: '' }))
  const entries: SourceEntry[] = []
  for (const m of modules) {
    const known = table.get(m.path)
    // The licence table is kept per build of the image (updater/licenses): a module that is not in it was never looked at.
    if (!known) fail(`${binaryName}: module ${m.path} ${m.version} is in the binary but not in its licence table`)
    if (known.version !== m.version) fail(`${binaryName}: module ${m.path} is ${m.version} in the binary but ${known.version} in its licence table`)
    const copyleft = known.licenses.filter(isCopyleftLicense)
    if (copyleft.length === 0) continue
    const url = `https://proxy.golang.org/${goProxyEscape(m.path)}/@v/${goProxyEscape(m.version)}.zip`
    const zip = await download(url)
    if (!vendored) {
      const h1 = goModuleHash(zip)
      if (h1 !== m.sum) fail(`${m.path} ${m.version}: the module zip hash ${h1} differs from the one in the binary (${m.sum})`)
    }
    const file = `go/${safeName(m.path)}@${m.version}.zip`
    entries.push({
      kind: 'go',
      source: m.path,
      version: m.version,
      installed: [binaryName],
      license: copyleft.join(', '),
      page: `https://pkg.go.dev/${m.path}@${m.version}`,
      how: vendored
        ? 'Go module proxy, at the version of the vendor list of the program (the licence table)'
        : `Go module proxy; the module hash ${m.sum} equals the one recorded in the binary`,
      files: [addFile(root, file, zip, url)],
    })
  }
  return entries
}

// ---------------------------------------------------------------- NuGet packages (LGPL, built from a public git repository)

/**
 * The source of the NuGet packages of an application whose id starts with a prefix (libfintx.*), in exactly the versions the image
 * ships. How the match is established, link by link:
 *   1. the assembly in the image is byte-identical to the one in the package downloaded from nuget.org (SHA-256);
 *   2. the package's own .nuspec names the git repository and the commit it was built from;
 *   3. the tarball of that commit is fetched from the repository host, and its git header names the same commit.
 * A package without a commit, a differing assembly or a tarball of another commit fails the run.
 */
async function collectNuget(deps: string, dlls: Map<string, Buffer>, prefix: string, root: string): Promise<SourceEntry[]> {
  const packages = parseDepsPackages(deps, prefix)
  if (packages.length === 0) fail('no NuGet package with the prefix "' + prefix + '" in the deps.json of the image')
  const groups = new Map<string, { url: string; commit: string; license: string; ids: Set<string>; version: string }>()
  for (const pkg of packages) {
    const lower = pkg.id.toLowerCase()
    const ver = pkg.version.toLowerCase()
    const url = 'https://api.nuget.org/v3-flatcontainer/' + lower + '/' + ver + '/' + lower + '.' + ver + '.nupkg'
    const files = readZip(await download(url))
    const asset = files.get(pkg.asset)
    const image = dlls.get(pkg.localPath)
    if (!asset || !image) fail(pkg.id + ' ' + pkg.version + ': ' + pkg.asset + ' is missing in the package or ' + pkg.localPath + ' in the image')
    if (sha256(asset) !== sha256(image)) fail(pkg.id + ' ' + pkg.version + ': ' + pkg.localPath + ' of the image differs from the assembly of the package on nuget.org')
    const nuspecName = [...files.keys()].find((n) => !n.includes('/') && n.endsWith('.nuspec'))
    const repo = parseNuspecRepository(nuspecName ? files.get(nuspecName)!.toString('utf-8') : '')
    if (!/^https:\/\/github\.com\/[\w.-]+\/[\w.-]+$/.test(repo.url) || !/^[0-9a-f]{40}$/.test(repo.commit)) {
      fail(pkg.id + ' ' + pkg.version + ': the package names no git repository and commit it was built from; no exact source can be found')
    }
    const key = repo.url + '@' + repo.commit
    const g = groups.get(key) ?? { ...repo, ids: new Set<string>(), version: pkg.version }
    g.ids.add(pkg.id)
    if (!g.version.split(', ').includes(pkg.version)) g.version += ', ' + pkg.version
    groups.set(key, g)
  }
  const entries: SourceEntry[] = []
  for (const g of groups.values()) {
    const url = g.url + '/archive/' + g.commit + '.tar.gz'
    const tgz = await download(url)
    if (!tarballIsCommit(tgz, g.commit)) fail(url + ': the tarball does not name the commit ' + g.commit)
    const name = g.url.split('/').pop()!
    entries.push({
      kind: 'nuget',
      source: g.url.replace('https://', ''),
      version: g.version,
      installed: [...g.ids].sort(),
      license: g.license,
      page: g.url + '/tree/' + g.commit,
      how: 'commit named by the .nuspec of each package (nuget.org); the assembly of each package is byte-identical to the one in the image; the tarball names the same commit in its git header',
      files: [addFile(root, 'nuget/' + safeName(name) + '-' + g.commit + '.tar.gz', tgz, url)],
    })
  }
  return entries
}

// ---------------------------------------------------------------- index and archive

export function renderIndex(o: {
  name: string
  tag: string
  image: string
  platforms: string[]
  base: string
  entries: SourceEntry[]
  notCovered: string[]
}): string {
  const lines: string[] = []
  lines.push(`# Source code of ${o.name} ${o.tag}`, '')
  lines.push(
    `This archive holds the source code that belongs to the container image \`${o.image}\` (platforms: ${o.platforms.join(', ')}; ${o.base}).`,
    'It covers every program and library of the image that is licensed under the GNU General Public License, the GNU Lesser General Public',
    'License or the Mozilla Public License, in exactly the version installed in this image: the complete corresponding source, including the',
    'build recipes (Alpine: APKBUILD and patches; Ubuntu: the Debian packaging in the .debian.tar and .dsc files; NuGet libraries: the git commit).',
    'The programs and libraries are used unmodified. The source code of Klarix itself is the repository https://github.com/sushiflux/Klarix at the tag of this release.',
    '',
    'Where a package carries several licences, the whole source package is included, whichever licence applies to a part of it.',
    'Every file is listed with its SHA-256 sum and where it came from.',
    '',
    '## Contents',
    '',
    '| Installed package(s) | Version | Licence | File in this archive | SHA-256 | Origin |',
    '|---|---|---|---|---|---|',
  )
  for (const e of o.entries) {
    for (const f of e.files) {
      lines.push(`| ${e.installed.join(', ')} | ${e.version} | ${e.license} | \`${f.path}\` | \`${f.sha256}\` | ${f.origin} |`)
    }
  }
  lines.push('', '## How each package was fetched and checked', '', '| Source package | Version | Page | How |', '|---|---|---|---|')
  for (const e of o.entries) lines.push(`| ${e.source} | ${e.version} | ${e.page} | ${e.how} |`)
  lines.push('')
  if (o.notCovered.length > 0) {
    lines.push('## Installed packages without GPL, LGPL or MPL licence', '', 'No source code is needed for these packages under those licences, so none is included:', '')
    lines.push(o.notCovered.join(', '), '')
  }
  return lines.join('\n')
}

function archive(outDir: string, folder: string, file: string): void {
  const gnu = run('tar', ['--version'], { allowFail: true }).out.includes('GNU tar')
  const flags = gnu ? ['--sort=name', '--owner=0', '--group=0', '--numeric-owner'] : []
  run('tar', [...flags, '-czf', file, folder], { cwd: outDir })
}

// ---------------------------------------------------------------- main

interface Options {
  image: string
  name: string
  tag: string
  out: string
  platforms: string[]
  go: Array<{ binary: string; table: string }>
  /** NuGet packages (id prefix) of the .deps.json at a path in the image. */
  nuget: Array<{ deps: string; prefix: string }>
  work: string
}

function parseArgs(argv: string[]): Options {
  const o: Options = { image: '', name: '', tag: '', out: '', platforms: [], go: [], nuget: [], work: '' }
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i]
    const v = argv[i + 1]
    if (a === '--image') o.image = v
    else if (a === '--name') o.name = v
    else if (a === '--tag') o.tag = v
    else if (a === '--out') o.out = v
    else if (a === '--work') o.work = v
    else if (a === '--platform') o.platforms.push(v)
    else if (a === '--go') {
      const [binary, table] = (v ?? '').split('=')
      if (!binary || !table) fail('--go needs <path in image>=<licence table>')
      o.go.push({ binary, table })
    } else if (a === '--nuget') {
      const [deps, prefix] = (v ?? '').split('=')
      if (!deps || !prefix) fail('--nuget needs <path of the .deps.json in the image>=<package id prefix>')
      o.nuget.push({ deps, prefix })
    } else continue
    i++
  }
  if (!o.image || !o.name || !o.tag || !o.out) fail('usage: collect-sources.ts --image <ref> --name <name> --tag <tag> --out <dir> [--platform <os/arch>]... [--go <path>=<table.tsv>]... [--nuget <deps.json>=<id prefix>]... [--work <dir>]')
  if (o.platforms.length === 0) o.platforms = ['linux/amd64', 'linux/arm64']
  return o
}

export async function main(argv: string[]): Promise<void> {
  const o = parseArgs(argv)
  const work = o.work ? resolve(o.work) : mkdtempSync(join(tmpdir(), 'klarix-sources-'))
  mkdirSync(work, { recursive: true })
  const outDir = resolve(o.out)
  mkdirSync(outDir, { recursive: true })
  const folder = `${o.name}-${o.tag}-sources`
  const root = join(outDir, folder)
  rmSync(root, { recursive: true, force: true })
  mkdirSync(root, { recursive: true })

  log(`Source code of ${o.image} (${o.platforms.join(', ')})`)
  const images = platformRefs(o.image, o.platforms)

  // Read the package inventory of every platform without starting the image.
  const apk = new Map<string, ApkPackage>()
  const deb = new Map<string, DebPackage>()
  const copyrights = new Map<string, string[]>()
  const goBinaries = new Map<string, Buffer>()
  const nugetInputs = new Map<string, { deps: string; dlls: Map<string, Buffer> }>()
  let release = ''
  let osName = ''
  const scratch = join(work, 'inventory')
  for (const img of images) {
    const dir = join(scratch, img.platform.replace('/', '-'))
    rmSync(dir, { recursive: true, force: true })
    mkdirSync(dir, { recursive: true })
    withContainer(img, (cp) => {
      if (cp(APK_DB, join(dir, 'installed'))) {
        for (const p of parseApkInstalled(readFileSync(join(dir, 'installed'), 'utf-8'))) apk.set(`${p.name}@${p.version}`, p)
        if (cp('/etc/alpine-release', join(dir, 'alpine-release'))) release = readFileSync(join(dir, 'alpine-release'), 'utf-8').trim()
        osName = `Alpine Linux ${release}`
      }
      if (cp('/var/lib/dpkg/status', join(dir, 'status'))) {
        const packages = parseDpkgStatus(readFileSync(join(dir, 'status'), 'utf-8'))
        for (const p of packages) {
          const key = `${p.name}@${p.version}`
          deb.set(key, p)
          if (!copyrights.has(key)) {
            const f = join(dir, `copyright-${safeName(p.name)}`)
            // a package without a copyright file counts as covered: its licence cannot be shown to be free of the GNU licences
            copyrights.set(key, cp(`/usr/share/doc/${p.name}/copyright`, f) ? debCopyleft(readFileSync(f, 'utf-8')) : ['(no copyright file)'])
          }
        }
        if (cp('/etc/os-release', join(dir, 'os-release'))) osName = /^PRETTY_NAME="?([^"\n]*)"?/m.exec(readFileSync(join(dir, 'os-release'), 'utf-8'))?.[1] ?? 'Linux'
      }
      for (const g of o.go) {
        const f = join(dir, `go-${safeName(g.binary)}`)
        if (!cp(g.binary, f)) fail(`${g.binary} is not in the image (${img.platform})`)
        goBinaries.set(`${img.platform}:${g.binary}`, readFileSync(f))
      }
      // the managed assemblies do not depend on the architecture: they are read once
      for (const n of o.nuget) {
        if (nugetInputs.has(n.deps)) continue
        const f = join(dir, 'deps-' + safeName(n.deps))
        if (!cp(n.deps, f)) fail(n.deps + ' is not in the image (' + img.platform + ')')
        const deps = readFileSync(f, 'utf-8')
        const dlls = new Map<string, Buffer>()
        for (const pkg of parseDepsPackages(deps, n.prefix)) {
          const d = join(dir, 'dll-' + safeName(pkg.localPath))
          if (!cp(n.deps.replace(/[^/]*$/, '') + pkg.localPath, d)) fail(pkg.localPath + ' of ' + pkg.id + ' is not in the image')
          dlls.set(pkg.localPath, readFileSync(d))
        }
        nugetInputs.set(n.deps, { deps, dlls })
      }
    })
    log(`  ${img.platform}: ${apk.size + deb.size} packages read so far`)
  }
  if (apk.size === 0 && deb.size === 0) fail('the image has neither an Alpine nor a dpkg package database')

  // The tools that fetch run on the platform of this machine (nothing is emulated); the sources do not depend on the architecture.
  const hostArch = process.arch === 'arm64' ? 'arm64' : 'amd64'
  const runner = images.find((i) => i.platform === `linux/${hostArch}`) ?? images[0]

  const entries: SourceEntry[] = []
  const expected = new Set<string>()
  if (apk.size > 0) {
    const packages = [...apk.values()]
    for (const p of packages) if (apkNeedsSource(p)) expected.add(p.name)
    const alpineRelease = release.split('.').slice(0, 2).join('.')
    entries.push(...(await collectAlpine(packages, runner, join(work, 'alpine'), root, alpineRelease)))
  }
  if (deb.size > 0) {
    const packages = [...deb.values()]
    for (const p of packages) if ((copyrights.get(`${p.name}@${p.version}`) ?? []).length > 0) expected.add(p.name)
    entries.push(...(await collectDebian(packages, copyrights, runner, join(work, 'debian-work'), root)))
  }
  const seenGo = new Set<string>()
  for (const g of o.go) {
    const table = parseGoLicenseTable(readFileSync(resolve(g.table), 'utf-8'))
    const binaries = [...goBinaries.entries()].filter(([k]) => k.endsWith(`:${g.binary}`))
    for (const [, data] of binaries) {
      for (const e of await collectGo(data, basename(g.binary), table, root)) {
        const key = `${e.source}@${e.version}@${e.installed[0]}`
        if (!seenGo.has(key)) {
          seenGo.add(key)
          entries.push(e)
          e.installed.forEach((n) => expected.add(n))
        }
      }
    }
  }

  for (const n of o.nuget) {
    const input = nugetInputs.get(n.deps)!
    for (const e of await collectNuget(input.deps, input.dlls, n.prefix, root)) {
      entries.push(e)
      e.installed.forEach((id) => expected.add(id))
    }
  }

  // No gap: every installed package that needs source is named by an entry, and every entry has files.
  const covered = new Set(entries.flatMap((e) => e.installed))
  const missing = [...expected].filter((n) => !covered.has(n) && !o.go.some((g) => basename(g.binary) === n))
  if (missing.length > 0) fail(`no source for: ${missing.join(', ')}`)
  for (const e of entries) if (e.files.length === 0) fail(`${e.source} ${e.version}: no files`)

  // Packages whose source package is shipped anyway (a sibling carries the GNU licence) are not "without source".
  const shipped = new Set(entries.filter((e) => e.kind === 'alpine' || e.kind === 'debian').map((e) => `${e.kind}:${e.source}@${e.version}`))
  const notCovered = [
    ...new Set([
      ...[...apk.values()].filter((p) => !shipped.has(`alpine:${p.origin}@${p.version}`)).map((p) => p.name),
      ...[...deb.values()].filter((p) => !shipped.has(`debian:${p.source}@${p.sourceVersion}`)).map((p) => p.name),
    ]),
  ].sort()
  const index = renderIndex({
    name: o.name,
    tag: o.tag,
    image: o.image.replace(/@sha256:[0-9a-f]+$/, ''),
    platforms: o.platforms,
    base: osName,
    entries,
    notCovered,
  })
  writeFileSync(join(root, 'SOURCES.md'), index)
  const file = `${folder}.tar.gz`
  rmSync(join(outDir, file), { force: true })
  archive(outDir, folder, file)
  rmSync(root, { recursive: true, force: true })
  if (!o.work) rmSync(work, { recursive: true, force: true })

  const size = statSync(join(outDir, file)).size
  const perKind = (k: string) => entries.filter((e) => e.kind === k).length
  log(`${file}: ${(size / 1048576).toFixed(1)} MiB, ${entries.length} source packages (alpine ${perKind('alpine')}, debian ${perKind('debian')}, go ${perKind('go')}, nuget ${perKind('nuget')}), ${entries.reduce((n, e) => n + e.files.length, 0)} files`)
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).catch((e) => {
    console.error(`::error::${e instanceof Error ? e.message : e}`)
    process.exit(1)
  })
}

