// Generates THIRD-PARTY-NOTICES.md from the real package metadata and enforces the licence policy.
//
//   node scripts/notices/generate.ts            regenerate the file, then check the policy
//   node scripts/notices/generate.ts --check    only check the policy, write nothing
//   node scripts/notices/generate.ts --out <file>   write to a scratch file instead of THIRD-PARTY-NOTICES.md (dry run)
//
// Sources: frontend/package-lock.json + frontend/node_modules (npm, production packages only) and
// backend/obj/project.assets.json and desktop/Klarix.Desktop/obj/project.assets.json + the NuGet cache (needs `npm ci --prefix frontend`,
// `dotnet restore backend/Klarix.Api.csproj` and `dotnet restore desktop/Klarix.Desktop/Klarix.Desktop.csproj -p:EnableWindowsTargeting=true` first). Packages listed in policy.json "forbiddenInShipped" (the proprietary SQL Server client components) make the run fail. Components that no package manager knows about
// are listed in scripts/notices/extra.json; the pre-built Rust programs of Velopack that the Windows program ships and their crates are in
// scripts/notices/velopack-programs.json; what the updater image bundles besides the updater itself (Docker CLI and Compose plugin,
// PostgreSQL client tools, the Alpine packages) is listed in scripts/notices/updater-image.json. The rules live in scripts/notices/policy.json
// (licence policy): the result is a failing exit code on missing, unknown or
// disallowed licences. Licences that need the owner's decision are flagged at the top of the file.
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { createHash } from 'node:crypto'
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const HERE = dirname(fileURLToPath(import.meta.url))
const ROOT = resolve(HERE, '..', '..')
const outIndex = process.argv.indexOf('--out')
const OUTPUT = outIndex > 0 && process.argv[outIndex + 1] ? resolve(process.argv[outIndex + 1]) : join(ROOT, 'THIRD-PARTY-NOTICES.md')

interface Policy {
  allowed: string[]
  review: string[]
  disallowed: string[]
  decisions: Record<string, { status: 'pending' | 'accepted'; reason: string; notice?: string; date: string }>
  overrides: Record<string, { license: string; source: string }>
  /** LGPL is refused everywhere except for these exact package ids (the key and the packages it needs at run time). */
  lgplExceptions: Record<string, { reason: string; includes: string[] }>
  /** Packages that must never be part of a shipped dependency set (image, installer, any release artifact). */
  forbiddenInShipped: Record<string, string>
}

interface Component {
  ecosystem: 'npm' | 'NuGet' | 'other'
  name: string
  version: string
  /** SPDX expression as found in the metadata, or a free text for unusual licences. */
  license: string
  url: string
  copyright: string
  licenseText: string
  /** Contents of NOTICE files and bundled licence files the package asks to pass on (Apache-2.0 section 4d). */
  noticeText: string
  /** How the licence was classified. */
  verdict: 'ok' | 'review' | 'disallowed' | 'unknown'
}

const policy: Policy = JSON.parse(readFileSync(join(HERE, 'policy.json'), 'utf-8'))
const extra: { components: Array<Partial<Component> & { name: string; version: string; license: string }> } = JSON.parse(
  readFileSync(join(HERE, 'extra.json'), 'utf-8'),
)

/** One program or library of the updater image (scripts/notices/updater-image.json). */
interface ImageEntry {
  name: string
  version: string
  license: string
  url: string
  copyright?: string
  /** Files under updater/licenses/ (or generated into /app/licenses/ at build time) that carry its texts. */
  files?: string[]
  /** Key in policy.json "decisions" that covers a licence outside the allowed list. */
  decision?: string
}
interface UpdaterImage {
  components: ImageEntry[]
  alpine: { release: string; observed: string; sources: string; packages: ImageEntry[] }
}
const updaterImage: UpdaterImage = JSON.parse(readFileSync(join(HERE, 'updater-image.json'), 'utf-8'))
/** The licence texts the updater image ships (committed, copied by updater/Dockerfile to /app/licenses). */
const IMAGE_LICENSES = join(ROOT, 'updater', 'licenses')
/** Files that the image build itself produces and that are therefore not in the repository. */
const BUILD_GENERATED = /^dotnet-runtime\//

// ---------------------------------------------------------------- licence classification

function normalizeId(id: string): string {
  return id.trim().replace(/^\(|\)$/g, '').replace(/\+$/, '-or-later')
}

/** Classifies an SPDX expression: AND needs every part, OR needs one acceptable alternative. */
export function classify(expression: string): Component['verdict'] {
  const expr = expression.trim()
  if (!expr) return 'unknown'
  const rank = { ok: 0, review: 1, disallowed: 2, unknown: 3 } as const
  const parseOr = (s: string): Component['verdict'] => {
    const alternatives = splitTop(s, ' OR ')
    if (alternatives.length > 1) {
      const verdicts = alternatives.map(parseAnd)
      return verdicts.reduce((best, v) => (rank[v] < rank[best] ? v : best))
    }
    return parseAnd(s)
  }
  const parseAnd = (s: string): Component['verdict'] => {
    const parts = splitTop(s, ' AND ')
    if (parts.length > 1) {
      const verdicts = parts.map(parseOr)
      return verdicts.reduce((worst, v) => (rank[v] > rank[worst] ? v : worst))
    }
    const single = s.trim()
    if (single.startsWith('(') && single.endsWith(')')) return parseOr(single.slice(1, -1))
    return classifyId(single.replace(/ WITH .*/, ''))
  }
  return parseOr(expr)
}

function splitTop(s: string, sep: string): string[] {
  const out: string[] = []
  let depth = 0
  let start = 0
  for (let i = 0; i < s.length; i++) {
    if (s[i] === '(') depth++
    else if (s[i] === ')') depth--
    else if (depth === 0 && s.startsWith(sep, i)) {
      out.push(s.slice(start, i))
      start = i + sep.length
      i += sep.length - 1
    }
  }
  out.push(s.slice(start))
  return out
}

function classifyId(rawId: string): Component['verdict'] {
  const id = normalizeId(rawId)
  const match = (list: string[]) => list.some((p) => (p.endsWith('*') ? id.startsWith(p.slice(0, -1)) : p === id))
  if (match(policy.disallowed)) return 'disallowed'
  if (match(policy.allowed)) return 'ok'
  if (match(policy.review)) return 'review'
  return 'unknown'
}

// ---------------------------------------------------------------- npm

const LICENSE_FILE = /^(licen[sc]e|copying|unlicense)(\.[a-z0-9]+)?$/i

function findLicenseFile(dir: string): string {
  if (!existsSync(dir)) return ''
  const hit = readdirSync(dir, { withFileTypes: true }).find((f) => f.isFile() && LICENSE_FILE.test(f.name))?.name
  return hit ? readFileSync(join(dir, hit), 'utf-8').replace(/\r\n/g, '\n').trim() : ''
}

const NOTICE_FILE = /^notice(\.[a-z0-9]+)?$/i

const readText = (file: string): string => readFileSync(file, 'utf-8').replace(/\r\n/g, '\n').trim()

/** NOTICE file plus the files of a "licenses" folder (third-party texts bundled inside a package). */
function findNoticeText(dir: string): string {
  if (!existsSync(dir)) return ''
  const parts: string[] = []
  const entries = readdirSync(dir, { withFileTypes: true })
  const notice = entries.find((f) => f.isFile() && NOTICE_FILE.test(f.name))?.name
  if (notice) parts.push(readText(join(dir, notice)))
  if (entries.some((f) => f.isDirectory() && f.name === 'licenses')) {
    for (const f of readdirSync(join(dir, 'licenses'), { withFileTypes: true })) {
      if (f.isFile()) parts.push(f.name + ':\n' + readText(join(dir, 'licenses', f.name)))
    }
  }
  return parts.join('\n\n')
}

/** Last resort for packages whose metadata names no licence: recognise the common texts. */
function detectLicense(text: string): string {
  if (/^MIT License/m.test(text) || /Permission is hereby granted, free of charge/.test(text)) return 'MIT'
  if (/Apache Licenses+Version 2.0/.test(text)) return 'Apache-2.0'
  return ''
}

function npmLicense(pkg: Record<string, unknown>): string {
  const l = pkg.license
  if (typeof l === 'string') return l
  if (l && typeof l === 'object' && 'type' in l) return String((l as { type: unknown }).type)
  const ls = pkg.licenses
  if (Array.isArray(ls)) return ls.map((x) => (typeof x === 'string' ? x : String((x as { type: unknown }).type))).join(' OR ')
  return ''
}

function repoUrl(pkg: Record<string, unknown>): string {
  const r = pkg.repository
  const raw = typeof r === 'string' ? r : r && typeof r === 'object' && 'url' in r ? String((r as { url: unknown }).url) : ''
  const clean = raw.replace(/^git\+/, '').replace(/\.git$/, '').replace(/^git:\/\//, 'https://').replace(/^ssh:\/\/git@/, 'https://')
  const home = typeof pkg.homepage === 'string' ? pkg.homepage : ''
  return clean || home
}

function npmComponents(problems: string[]): Component[] {
  const frontend = join(ROOT, 'frontend')
  const lockFile = join(frontend, 'package-lock.json')
  if (!existsSync(join(frontend, 'node_modules'))) {
    problems.push('frontend/node_modules is missing: run `npm ci --prefix frontend` first.')
    return []
  }
  const lock = JSON.parse(readFileSync(lockFile, 'utf-8')) as { packages: Record<string, { dev?: boolean; optional?: boolean; version?: string }> }
  const out = new Map<string, Component>()
  for (const [path, entry] of Object.entries(lock.packages)) {
    if (!path || entry.dev) continue
    const dir = join(frontend, path)
    const pkgFile = join(dir, 'package.json')
    if (!existsSync(pkgFile)) {
      // optional packages of other platforms are legitimately absent
      if (!entry.optional) problems.push(`npm package at ${path} is in the lockfile but not installed.`)
      continue
    }
    const pkg = JSON.parse(readFileSync(pkgFile, 'utf-8')) as Record<string, unknown>
    const name = String(pkg.name ?? path.replace(/^.*node_modules\//, ''))
    const version = String(pkg.version ?? entry.version ?? '')
    const key = `${name}@${version}`
    if (out.has(key)) continue
    const override = policy.overrides[name]
    const licenseText = findLicenseFile(dir)
    const license = override?.license ?? (npmLicense(pkg) || detectLicense(licenseText))
    const author = typeof pkg.author === 'string' ? pkg.author : pkg.author && typeof pkg.author === 'object' ? String((pkg.author as { name?: string }).name ?? '') : ''
    out.set(key, {
      ecosystem: 'npm',
      name,
      version,
      license,
      url: repoUrl(pkg),
      copyright: author,
      licenseText,
      noticeText: findNoticeText(dir),
      verdict: classify(license),
    })
  }
  return [...out.values()]
}

// ---------------------------------------------------------------- NuGet

function tag(xml: string, name: string): string {
  const m = new RegExp(`<${name}(?:\\s[^>]*)?>([\\s\\S]*?)</${name}>`, 'i').exec(xml)
  return m ? m[1].trim() : ''
}

/**
 * The restore results of the two shipped .NET products: the server (backend, the Docker image) and the Windows program (desktop; it hosts the
 * backend, so its list holds the backend's packages again plus the WebView2 SDK and Velopack). Components are listed once per id and version.
 */
const NUGET_ASSET_FILES = [
  { file: join(ROOT, 'backend', 'obj', 'project.assets.json'), restore: 'dotnet restore backend/Klarix.Api.csproj' },
  { file: join(ROOT, 'desktop', 'Klarix.Desktop', 'obj', 'project.assets.json'), restore: 'dotnet restore desktop/Klarix.Desktop/Klarix.Desktop.csproj -p:EnableWindowsTargeting=true' },
]

function nugetComponents(problems: string[]): Component[] {
  const seen = new Map<string, Component>()
  for (const { file, restore } of NUGET_ASSET_FILES) {
    for (const c of nugetComponentsOf(file, restore, problems)) seen.set(`${c.name}@${c.version}`, seen.get(`${c.name}@${c.version}`) ?? c)
  }
  return [...seen.values()]
}

function nugetComponentsOf(assetsFile: string, restore: string, problems: string[]): Component[] {
  if (!existsSync(assetsFile)) {
    problems.push(`${assetsFile.slice(ROOT.length + 1).replace(/\\/g, '/')} is missing: run \`${restore}\` first.`)
    return []
  }
  const assets = JSON.parse(readFileSync(assetsFile, 'utf-8')) as {
    targets: Record<string, Record<string, { type: string; runtime?: unknown; native?: unknown; resource?: unknown; runtimeTargets?: unknown }>>
    libraries: Record<string, { type: string; path: string }>
    packageFolders: Record<string, unknown>
  }
  const folders = Object.keys(assets.packageFolders)
  const target = Object.values(assets.targets)[0] ?? {}
  const out: Component[] = []
  for (const [id, lib] of Object.entries(assets.libraries)) {
    if (lib.type !== 'package') continue
    const t = target[id]
    // analyzers and build-only packages are not part of the shipped output
    if (t && !(t.runtime || t.native || t.resource || t.runtimeTargets)) continue
    const [name, version] = id.split('/')
    const dir = folders.map((f) => join(f, lib.path)).find((d) => existsSync(d))
    if (!dir) {
      problems.push(`NuGet package ${id} is not in the NuGet cache.`)
      continue
    }
    const nuspecName = readdirSync(dir).find((f) => f.endsWith('.nuspec'))
    const nuspec = nuspecName ? readFileSync(join(dir, nuspecName), 'utf-8') : ''
    const licenseTag = /<license\s+type="(\w+)">([^<]+)<\/license>/i.exec(nuspec)
    const override = policy.overrides[name]
    let license = override?.license ?? ''
    let text = ''
    if (licenseTag) {
      if (!license && licenseTag[1].toLowerCase() === 'expression') license = licenseTag[2].trim()
      if (licenseTag[1].toLowerCase() === 'file') {
        const f = join(dir, licenseTag[2].trim())
        if (existsSync(f)) text = readFileSync(f, 'utf-8').replace(/\r\n/g, '\n').trim()
      }
    }
    if (!text) text = findLicenseFile(dir)
    if (!license) license = detectLicense(text)
    out.push({
      ecosystem: 'NuGet',
      name,
      version,
      license,
      url: tag(nuspec, 'projectUrl'),
      copyright: tag(nuspec, 'copyright') || tag(nuspec, 'authors'),
      licenseText: text,
      noticeText: findNoticeText(dir),
      verdict: classify(license),
    })
  }
  return out
}

// ---------------------------------------------------------------- other components

function otherComponents(): Component[] {
  return extra.components.map((c) => ({
    ecosystem: 'other' as const,
    name: c.name,
    version: c.version,
    license: c.license,
    url: c.url ?? '',
    copyright: c.copyright ?? '',
    licenseText: c.licenseText ?? '',
    noticeText: '',
    verdict: classify(c.license),
  }))
}

// ---------------------------------------------------------------- output

const canonical = (id: string): string => {
  const f = join(HERE, 'licenses', `${normalizeId(id)}.txt`)
  return existsSync(f) ? readFileSync(f, 'utf-8').replace(/\r\n/g, '\n').trim() : ''
}

function sha(s: string): string {
  return createHash('sha256').update(s).digest('hex').slice(0, 12)
}

function render(components: Component[]): string {
  const sorted = [...components].sort((a, b) => a.ecosystem.localeCompare(b.ecosystem) || a.name.localeCompare(b.name, 'en'))
  const lines: string[] = []
  lines.push('# Third-party notices', '')
  lines.push(
    'Klarix contains the third-party components listed below. This file is generated by `scripts/notices/generate.ts` from the real',
    'package metadata (npm lockfile, NuGet restore result, `scripts/notices/extra.json`, `scripts/notices/velopack-programs.json`). Do not edit it by hand.',
    '',
  )

  // Components whose licence is not one of the plain permissive ones are called out first. The text is
  // customer-facing; the internal reason of a pending decision only goes to the CI log and the report.
  const attention = sorted.filter((c) => c.verdict === 'review' || policy.decisions[c.name])
  if (attention.length > 0) {
    lines.push('## Components with special licence terms', '')
    const byNotice = new Map<string, Component[]>()
    for (const c of attention) {
      const note = policy.decisions[c.name]?.notice ?? 'See the licence text below.'
      const key = `${c.license}\u0000${note}`
      byNotice.set(key, [...(byNotice.get(key) ?? []), c])
    }
    for (const [key, list] of byNotice) {
      const [license, note] = key.split('\u0000')
      lines.push(`- **${list.map((c) => `${c.name} ${c.version}`).join(', ')}**: \`${license}\`. ${note}`)
    }
    lines.push('')
  }

  const counts = new Map<string, number>()
  for (const c of sorted) counts.set(c.license || '(unknown)', (counts.get(c.license || '(unknown)') ?? 0) + 1)
  lines.push('## Summary by licence', '', '| Licence | Components |', '|---|---|')
  for (const [l, n] of [...counts.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]))) lines.push(`| ${l} | ${n} |`)
  lines.push('')

  const seenTexts = new Map<string, string>()
  const usedCanonical = new Set<string>()
  for (const eco of ['npm', 'NuGet', 'other'] as const) {
    const group = sorted.filter((c) => c.ecosystem === eco)
    if (group.length === 0) continue
    lines.push(`## ${eco === 'other' ? 'Other components' : eco === 'npm' ? 'Frontend (npm)' : 'Backend (NuGet)'}`, '')
    for (const c of group) {
      lines.push(`### ${c.name} ${c.version}`, '')
      lines.push(`- Licence: \`${c.license || 'unknown'}\``)
      if (c.url) lines.push(`- Source: ${c.url}`)
      if (c.copyright) lines.push(`- Copyright: ${c.copyright.replace(/\s+/g, ' ')}`)
      lines.push('')
      if (c.licenseText) {
        const h = sha(c.licenseText)
        const first = seenTexts.get(h)
        if (first) {
          lines.push(`Licence text: identical to the one of ${first}.`, '')
        } else {
          seenTexts.set(h, `${c.name} ${c.version}`)
          lines.push('```text', c.licenseText, '```', '')
        }
      }
      if (c.noticeText) lines.push('NOTICE of the package (to be passed on):', '', '```text', c.noticeText, '```', '')
      if (!c.licenseText) {
        const ids = c.license.split(/\s+(?:OR|AND)\s+|[()]/).map((s) => s.trim()).filter((s) => s && s !== 'OR' && s !== 'AND')
        const known = ids.filter((id) => canonical(id))
        known.forEach((id) => usedCanonical.add(normalizeId(id)))
        lines.push(known.length > 0 ? `Licence text: see "${known.join('", "')}" in the appendix.` : 'Licence text: see the source above.', '')
      }
    }
  }

  lines.push(...renderWindowsProgram(usedCanonical))

  if (usedCanonical.size > 0) {
    lines.push('## Appendix: licence texts', '')
    for (const id of [...usedCanonical].sort()) lines.push(`### ${id}`, '', '```text', canonical(id), '```', '')
  }

  lines.push(...renderUpdaterImage())

  lines.push(
    '## Container image',
    '',
    'The container image additionally contains the packages of the Linux distribution in the Microsoft .NET runtime base image (Ubuntu).',
    'Their licence texts are in `/usr/share/doc/<package>/copyright` inside the image.',
    '',
  )
  lines.push(...sourceCodeSection())
  return lines.join('\n')
}

/**
 * Where the complete corresponding source of the GPL, LGPL and MPL packages in the two images is: the release workflow (job "sources",
 * scripts/notices/collect-sources.ts) publishes it as files of the GitHub release of the same version. The notice texts in policy.json
 * point to this section by its title.
 */
export function sourceCodeSection(): string[] {
  return [
    '## Source code of the container images',
    '',
    'Both container images (`ghcr.io/sushiflux/klarix`, the app, and `ghcr.io/sushiflux/klarix-updater`, the updater) contain programs and',
    'libraries of their Linux base systems (Ubuntu in the app image, Alpine Linux in the updater image) that are licensed under the GNU',
    'General Public License, the GNU Lesser General Public License or the Mozilla Public License. They are used unmodified, as separate',
    'programs and shared libraries.',
    '',
    'The complete corresponding source code of exactly the versions in an image is published with every release of Klarix, as files of the',
    'GitHub release (https://github.com/sushiflux/Klarix/releases) that belongs to the image version. The image version is its version tag',
    '(also the label `org.opencontainers.image.version`); the release tag is `v` plus that version, with `-nightly` or `-beta` appended for a',
    'Nightly or Beta release. For example, the image `2026.12.9.0.6` belongs to the release `v2026.12.9.0.6-nightly` or `v2026.12.9.0.6-beta`,',
    'and a full release `v2026.12.9` has the image `2026.12.9`.',
    '',
    '| Image | File of the release |',
    '|---|---|',
    '| `ghcr.io/sushiflux/klarix` | `klarix-<release tag>-sources.tar.gz` |',
    '| `ghcr.io/sushiflux/klarix-updater` | `klarix-updater-<release tag>-sources.tar.gz` |',
    '',
    'Each archive holds an index, `SOURCES.md` (package, version, licence, origin and SHA-256 sum of every file), the source packages of the',
    'distribution (Alpine: build recipe, patches and source archives; Ubuntu: `.dsc` file, original and Debian packaging archives) and, in the',
    'updater archive, the source of the Go modules under the Mozilla Public License that are linked into the Compose plugin. The app archive',
    'also holds the source of the libfintx libraries (GNU Lesser General Public License) at the git commit the shipped packages were built',
    'from. The files are fetched from the archives of the distribution when the release is built and compared with the checksums that it',
    'publishes. The source code of Klarix itself is the repository https://github.com/sushiflux/Klarix at the tag of the release.',
    '',
  ]
}

// ---------------------------------------------------------------- updater image

/** The licence ids of an SPDX expression (without WITH exceptions, AND, OR and parentheses). */
export function licenseIds(expression: string): string[] {
  return expression
    .replace(/\s+WITH\s+[A-Za-z0-9.+-]+/g, '')
    .split(/\s+(?:AND|OR)\s+|[()]/)
    .map((x) => x.trim())
    .filter(Boolean)
}

/** The exception ids of an SPDX expression ("A WITH B" yields B). */
function exceptionIds(expression: string): string[] {
  return [...expression.matchAll(/\bWITH\s+([A-Za-z0-9.+-]+)/g)].map((m) => m[1])
}

/** The text file of a licence id under updater/licenses/spdx (the "-or-later" variant of the GPL 2 shares the text of the "-only" file). */
export function spdxTextFile(id: string): string {
  const mapped = id === 'GPL-2.0-or-later' ? 'GPL-2.0-only' : id
  return join(IMAGE_LICENSES, 'spdx', `${mapped}.txt`)
}

/** Checks scripts/notices/updater-image.json against the policy and the shipped texts. Exported for the tests. */
export function checkUpdaterImage(
  img: UpdaterImage = updaterImage,
  decisions: Policy['decisions'] = policy.decisions,
): { errors: string[]; warnings: string[] } {
  const errors: string[] = []
  const warnings: string[] = []
  const pending = new Set<string>()
  for (const e of [...img.components, ...img.alpine.packages]) {
    const label = `${e.name} ${e.version} (updater image, "${e.license || 'no licence'}")`
    if (!e.license || !e.version || !e.url) {
      errors.push(`${label}: licence, version and source address are required.`)
      continue
    }
    if (classify(e.license) !== 'ok') {
      if (!e.decision) errors.push(`${label}: licence is not on the allowed list. Add a "decision" key to scripts/notices/updater-image.json that exists in policy.json "decisions" (the owner decides).`)
      else if (!decisions[e.decision]) errors.push(`${label}: decision "${e.decision}" is not in policy.json "decisions".`)
      else if (decisions[e.decision].status === 'pending') pending.add(e.decision)
    } else if (e.decision) {
      errors.push(`${label}: has a decision key but the licence is allowed; remove "${e.decision}".`)
    }
    for (const f of e.files ?? []) {
      if (!BUILD_GENERATED.test(f) && !existsSync(join(IMAGE_LICENSES, f))) errors.push(`${label}: updater/licenses/${f} is missing.`)
    }
  }
  // Every licence of an Alpine package needs its text in the image (the Alpine packages carry none of their own).
  for (const e of img.alpine.packages) {
    for (const id of [...licenseIds(e.license), ...exceptionIds(e.license)]) {
      if (!existsSync(spdxTextFile(id))) errors.push(`${e.name} ${e.version} (updater image): no text for ${id} in updater/licenses/spdx/.`)
    }
  }
  // The GCC runtime libraries are GPL-3.0 upstream with the runtime library exception; its text must travel with them.
  if (!existsSync(join(IMAGE_LICENSES, 'spdx', 'GCC-exception-3.1.txt'))) errors.push('updater/licenses/spdx/GCC-exception-3.1.txt is missing (libstdc++ and libgcc).')
  for (const key of pending) warnings.push(`updater image: owner decision pending for "${key}". ${decisions[key].reason}`)
  return { errors, warnings }
}

// ---------------------------------------------------------------- Windows program (Velopack programs)

/** The pre-built Rust programs of Velopack that ship with the Windows program (scripts/notices/velopack-programs.json). */
interface VelopackPrograms {
  velopack: { name: string; version: string; license: string; url: string; copyright: string; source: string }
  native: Array<{ name: string; version: string; license: string; url: string; copyright?: string }>
  crates: Array<{ name: string; version: string; license: string; url: string }>
}
const velopackPrograms: VelopackPrograms = JSON.parse(readFileSync(join(HERE, 'velopack-programs.json'), 'utf-8'))

/** True when `test` holds for the ids an SPDX expression needs: every part of an AND, one alternative of an OR. */
export function needsOnly(expression: string, test: (id: string) => boolean): boolean {
  const parseOr = (s: string): boolean => splitTop(s, ' OR ').some(parseAnd)
  const parseAnd = (s: string): boolean =>
    splitTop(s, ' AND ').every((part) => {
      const single = part.trim()
      if (single.startsWith('(') && single.endsWith(')')) return parseOr(single.slice(1, -1))
      return test(normalizeId(single.replace(/ WITH .*/, '')))
    })
  return parseOr(expression.trim())
}

/**
 * Checks scripts/notices/velopack-programs.json: every entry names its version, licence and source, the licence is on the allowed list, and
 * the text of every licence it needs is in scripts/notices/licenses/ (the appendix of the notices prints it). Exported for the tests.
 */
export function checkVelopackPrograms(doc: VelopackPrograms = velopackPrograms): { errors: string[] } {
  const errors: string[] = []
  const entries = [{ ...doc.velopack }, ...doc.native, ...doc.crates]
  if (doc.crates.length === 0) errors.push('velopack-programs.json lists no crates.')
  for (const e of entries) {
    const label = `${e.name} ${e.version} (Velopack programs, "${e.license || 'no licence'}")`
    if (!e.license || !e.version || !e.url) {
      errors.push(`${label}: licence, version and source address are required.`)
      continue
    }
    if (classify(e.license) !== 'ok') errors.push(`${label}: licence is not on the allowed list in scripts/notices/policy.json.`)
    else if (!needsOnly(e.license, (id) => classifyId(id) === 'ok' && canonical(id) !== '')) {
      errors.push(`${label}: no text in scripts/notices/licenses/ for the licence the entry needs.`)
    }
  }
  const seen = new Set<string>()
  for (const c of doc.crates) {
    const key = `${c.name}@${c.version}`
    if (seen.has(key)) errors.push(`${key}: listed twice in velopack-programs.json.`)
    seen.add(key)
  }
  return { errors }
}

/** The WebView2 SDK, Velopack and what it bundles: what the Windows program contains besides the NuGet packages listed above. */
function renderWindowsProgram(used: Set<string>): string[] {
  const v = velopackPrograms
  const entries = [v.velopack, ...v.native, ...v.crates]
  for (const e of entries) {
    for (const id of licenseIds(e.license)) if (canonical(id) && classifyId(id) === 'ok') used.add(normalizeId(id))
  }
  const lines: string[] = []
  lines.push(
    '## Windows program',
    '',
    'The Windows program (`Klarix.exe`) contains the NuGet packages above (the backend and its dependencies, the Microsoft WebView2 SDK and Velopack),',
    'the .NET and ASP.NET Core runtime (self-contained, MIT; the licence and the third-party notices of the runtime packs are in the folder',
    '`licenses` next to `Klarix.exe`) and the Velopack programs listed below.',
    '',
    'The Microsoft WebView2 Runtime, which draws the window, is not part of Klarix: it is part of Windows 11 (or installed by Microsoft\'s own',
    'installer) and is licensed by Microsoft under its own terms. Only the WebView2 SDK (`WebView2Loader.dll` and the .NET wrapper) is shipped; Microsoft\'s licence',
    'for it is reproduced above under Microsoft.Web.WebView2.',
    '',
    `### ${v.velopack.name} ${v.velopack.version}`,
    '',
    `- Licence: \`${v.velopack.license}\``,
    `- Source: ${v.velopack.url}`,
    `- Copyright: ${v.velopack.copyright}`,
    '',
    'Velopack creates the installer and updates the program. Its programs (`Update.exe`, the launcher stub next to `Klarix.exe` and `Setup.exe`) are',
    'written in Rust and contain the libraries below, each under its own licence (texts in the appendix). The list was taken from the binaries and the Cargo files of Velopack 1.2.161 (see scripts/notices/velopack-programs.json).',
    '',
  )
  for (const n of v.native) lines.push(`- **${n.name}**: \`${n.license}\`. ${n.url}${n.copyright ? ` ${n.copyright}` : ''}`)
  lines.push('', '| Crate | Version | Licence | Source |', '|---|---|---|---|')
  for (const c of v.crates) lines.push(`| ${c.name} | ${c.version} | ${c.license} | ${c.url} |`)
  lines.push('')
  return lines
}

function renderUpdaterImage(): string[] {
  const img = updaterImage
  const lines: string[] = []
  lines.push(
    '## Updater image',
    '',
    'The image of the optional updater (`ghcr.io/sushiflux/klarix-updater`, used by Docker Compose installations) bundles the programs',
    'listed here besides the updater itself. They are used unmodified, as separate programs and libraries. The licence texts, the NOTICE',
    'files and the lists of the Go modules linked into the Docker programs are inside that image in `/app/licenses/`.',
    '',
    '### Programs',
    '',
  )
  for (const c of img.components) {
    lines.push(`- **${c.name} ${c.version}**: \`${c.license}\`. ${c.url}`)
    if (c.copyright) lines.push(`  ${c.copyright}`)
  }
  lines.push('', `### Alpine Linux ${img.alpine.release} base system and libraries`, '')
  lines.push(
    `Package versions as of the last check (Alpine ${img.alpine.observed}); the image applies the current Alpine ${img.alpine.release} updates when it is built.`,
    `The source code of the packages under the GNU and Mozilla licences is published with every release (section "Source code of the container images" below). Build recipes and source archives of every package: ${img.alpine.sources}.`,
    '',
    '| Package | Version | Licence | Upstream |',
    '|---|---|---|---|',
  )
  for (const p of img.alpine.packages) lines.push(`| ${p.name} | ${p.version} | ${p.license} | ${p.url} |`)
  lines.push('')
  const notes = new Map<string, string[]>()
  for (const e of [...img.components, ...img.alpine.packages]) {
    if (e.decision) notes.set(e.decision, [...(notes.get(e.decision) ?? []), e.name])
  }
  if (notes.size > 0) {
    lines.push('### Components with special licence terms', '')
    for (const [key, names] of notes) {
      lines.push(`- **${names.join(', ')}**: ${policy.decisions[key]?.notice ?? 'See the licence text in /app/licenses/.'}`)
    }
    lines.push('')
  }
  return lines
}

// ---------------------------------------------------------------- main

function main(): number {
  const checkOnly = process.argv.includes('--check')
  const problems: string[] = []
  const components = [...npmComponents(problems), ...nugetComponents(problems), ...otherComponents()]
  const errors = [...problems]
  const warnings: string[] = []

  const lgplAllowed = new Set(Object.entries(policy.lgplExceptions).flatMap(([id, e]) => [id, ...e.includes]).map((n) => n.toLowerCase()))
  const forbidden = new Map(Object.entries(policy.forbiddenInShipped).map(([n, why]) => [n.toLowerCase(), why]))

  for (const c of components) {
    const label = `${c.name} ${c.version} (${c.ecosystem}, "${c.license || 'no licence'}")`
    const why = forbidden.get(c.name.toLowerCase())
    if (why) {
      errors.push(`${label}: must not be part of a shipped dependency set. ${why}`)
      continue
    }
    // LGPL is refused for every package except the exact ids of policy "lgplExceptions"; those still need an accepted decision.
    const isLgpl = /(^|[\s(])LGPL-/.test(c.license)
    if (isLgpl && lgplAllowed.has(c.name.toLowerCase())) {
      const d = policy.decisions[c.name]
      if (!d) errors.push(`${label}: LGPL exception without a recorded decision in policy.json "decisions".`)
      else if (d.status === 'pending') warnings.push(`${label}: owner decision pending. ${d.reason}`)
    } else if (isLgpl) {
      errors.push(`${label}: LGPL is only allowed for the exact packages in policy.json "lgplExceptions" (libfintx.FinTS).`)
      continue
    }
    if (isLgpl && lgplAllowed.has(c.name.toLowerCase())) {
      // verdict handled above
    } else if (c.verdict === 'unknown') errors.push(`${label}: licence missing or unknown. Add it to scripts/notices/policy.json "overrides" with a source after looking it up.`)
    else if (c.verdict === 'disallowed') errors.push(`${label}: licence is not allowed in this product.`)
    else if (c.verdict === 'review' || policy.decisions[c.name]) {
      const d = policy.decisions[c.name]
      if (!d) errors.push(`${label}: licence needs the owner's decision first. Record it in scripts/notices/policy.json "decisions".`)
      else if (d.status === 'pending') warnings.push(`${label}: owner decision pending. ${d.reason}`)
    }
    if (c.ecosystem !== 'other' && c.verdict !== 'unknown' && !c.licenseText && !c.license.split(/\s+(?:OR|AND)\s+|[()]/).some((id) => id.trim() && canonical(id))) {
      errors.push(`${label}: no licence text shipped by the package and no canonical text in scripts/notices/licenses/.`)
    }
  }

  const image = checkUpdaterImage()
  errors.push(...image.errors)
  warnings.push(...image.warnings)
  errors.push(...checkVelopackPrograms().errors)

  const text = render(components)
  if (!checkOnly) {
    writeFileSync(OUTPUT, text)
    console.log(`${OUTPUT} written: ${components.length} components.`)
  } else {
    console.log(`${components.length} components checked.`)
  }
  for (const w of warnings) console.warn(`::warning::${w}`)
  for (const e of errors) console.error(`::error::${e}`)
  return errors.length > 0 ? 1 : 0
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exit(main())
}
