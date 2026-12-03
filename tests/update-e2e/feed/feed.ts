// Generates the fake GitHub release list ("GET /repos/sushiflux/Klarix/releases") that the update end-to-end harness serves.
// The app and the updater read the same JSON the real API returns, so they exercise their real parsing; the data is invented.
//
// usage: node feed.ts <scenario|tag,tag,...> [output.json]     (stdout without an output file)
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { writeFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

export const REPOSITORY = 'sushiflux/Klarix'

// The fake versions of the harness (scripts/lib.sh uses the same values).
export const OLD = 'v2026.12.1.0.1-nightly'
export const NEW = 'v2026.12.12.0.88-nightly'
export const BROKEN = 'v2026.12.13.0.89-nightly'
// Two more builds after "new" for the series of one-click updates in a row (old -> new -> chain2 -> chain3).
export const CHAIN2 = 'v2026.12.14.0.90-nightly'
export const CHAIN3 = 'v2026.12.15.0.91-nightly'
// Older than the installed version: a real downgrade under the product's order (backend/Versioning/VersionId.cs, CompareForUpdate: year, then
// commit counter, the month is ignored because the counter runs per year). Month and day numbers must not be mistaken for the order: a tag of an
// earlier MONTH of the same year but a higher counter would be NEWER. The year before is unambiguous (feed.test.ts checks it against OLD).
export const DOWNGRADE = 'v2025.12.30.0.5-nightly'
// A build that appears after the update target was requested: the "target_outdated" case.
export const NEWER = 'v2026.12.16.0.92-nightly'

// The transition scenario (the last release on PostgreSQL to the first SQLite release): LEGACY is LAST_POSTGRES_TAG of .github/workflows/ci.yml,
// TRANS is the working tree built under a version above it (scripts/lib.sh E2E_T_ID).
export const LEGACY = 'v2026.12.13.0.80-nightly'
export const TRANS = 'v2026.12.20.0.100-nightly'

// What each named scenario lists, newest first like the real API.
export const SCENARIOS: Record<string, string[]> = {
  none: [],
  'old-only': [OLD],
  new: [NEW, OLD],
  broken: [BROKEN, NEW, OLD],
  newer: [NEWER, NEW, OLD],
  chain2: [CHAIN2, NEW, OLD],
  chain3: [CHAIN3, CHAIN2, NEW, OLD],
  downgrade: [DOWNGRADE, OLD],
  'legacy-only': [LEGACY],
  transition: [TRANS, LEGACY],
  'transition-broken': [BROKEN, LEGACY],
}

// The tag shape the app accepts (backend/Services/UpdateCheckService.cs, TagPattern): five segments for nightly and beta builds.
const RE_TAG = /^v(\d{4}\.\d{1,2}\.\d+(?:\.\d+\.\d+)?)(?:-(nightly|beta))?$/

export interface FakeRelease {
  tag_name: string
  name: string
  draft: boolean
  prerelease: boolean
  html_url: string
  published_at: string
  body: string
}

/** The release notes in the changelog layout of the release workflow: English block, then German block, invented text. */
export function notesFor(tag: string): string {
  const id = tag.replace(/-(nightly|beta)$/, '')
  const heading = `## ${id} (α) · Docker`
  return [
    '<a id="english"></a>',
    '## English',
    '',
    heading,
    '',
    '### Dashboard',
    '- 🔄 **Change:** Example entry for the update test.',
    '',
    '---',
    '',
    '<a id="deutsch"></a>',
    '## Deutsch',
    '',
    heading,
    '',
    '### Dashboard',
    '- 🔄 **Geändert:** Beispiel-Eintrag für den Update-Test.',
    '',
  ].join('\n')
}

export function releaseFor(tag: string, index: number): FakeRelease {
  const m = RE_TAG.exec(tag)
  if (!m) throw new Error(`"${tag}" is not a release tag of this product (v<year>.<month>.<commit>[.<n>.<n>][-nightly|-beta]).`)
  // Newest first: each entry is published a day before the previous one; the dates only have to be plausible.
  const published = new Date(Date.UTC(2026, 11, 1, 12, 0, 0) - index * 24 * 3600 * 1000).toISOString().replace('.000Z', 'Z')
  return {
    tag_name: tag,
    name: `Klarix ${tag}`,
    draft: false,
    prerelease: m[2] !== undefined,
    html_url: `https://github.com/${REPOSITORY}/releases/tag/${tag}`,
    published_at: published,
    body: notesFor(tag),
  }
}

/** Resolves a scenario name or a comma-separated tag list into the JSON text of the release list. */
export function buildFeed(spec: string): string {
  const tags = spec in SCENARIOS ? SCENARIOS[spec] : spec.split(',').map((t) => t.trim()).filter((t) => t.length > 0)
  if (!(spec in SCENARIOS) && tags.length === 0) {
    throw new Error(`Unknown scenario "${spec}". Known: ${Object.keys(SCENARIOS).join(', ')}, or a comma-separated list of tags.`)
  }
  return JSON.stringify(tags.map((t, i) => releaseFor(t, i)), null, 2) + '\n'
}

function main(argv: string[]): number {
  const [spec, out] = argv
  if (!spec) {
    console.error('usage: feed.ts <scenario|tag,tag,...> [output.json]')
    return 2
  }
  let json: string
  try {
    json = buildFeed(spec)
  } catch (e) {
    console.error((e as Error).message)
    return 1
  }
  if (out) writeFileSync(out, json)
  else process.stdout.write(json)
  return 0
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
