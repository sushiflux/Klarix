// Extracts one version's entry from a bilingual customer changelog (skill "release", changelogs.md).
// The GitHub release body is only that version's entry, English and German, never the whole file.
// Shared by the release workflow and by release-notes.test.ts.
//
// File layout (see CHANGELOG.md): title, language links, then
//   <a id="english"></a> ## English  ... ## v<version> entries ...
//   <a id="deutsch"></a> ## Deutsch  ... ## v<version> entries ...
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { readFileSync, writeFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

export const NEUTRAL_EN = 'No user-visible changes.'
export const NEUTRAL_DE = 'Keine sichtbaren Änderungen.'

const RE_ENTRY_HEADING = /^## v(\d[\d.]*)(?: \([αβ]\))?(?: · .*)?\s*$/
const RE_LANG_EN = /<a id="english"><\/a>/
const RE_LANG_DE = /<a id="deutsch"><\/a>/

export interface Entry {
  heading: string
  id: string
  body: string
}

/** Splits a changelog into its English and German halves by the anchors. */
export function splitLanguages(markdown: string): { en: string; de: string } {
  const lines = markdown.split(/\r?\n/)
  const iEn = lines.findIndex((l) => RE_LANG_EN.test(l))
  const iDe = lines.findIndex((l) => RE_LANG_DE.test(l))
  if (iEn < 0 || iDe < 0 || iDe < iEn) {
    throw new Error('Changelog has no English/German anchors (<a id="english"> before <a id="deutsch">).')
  }
  return { en: lines.slice(iEn, iDe).join('\n'), de: lines.slice(iDe).join('\n') }
}

/** All stamped entries of one language block, newest first as written. Placeholder headings (vNEXT) are not entries. */
export function parseEntries(block: string): Entry[] {
  const entries: Entry[] = []
  let cur: { heading: string; id: string; lines: string[] } | null = null
  for (const line of block.split(/\r?\n/)) {
    const m = RE_ENTRY_HEADING.exec(line)
    if (m) {
      if (cur) entries.push({ heading: cur.heading, id: cur.id, body: trimBody(cur.lines) })
      cur = { heading: line.trim(), id: m[1], lines: [] }
    } else if (/^##? /.test(line) && !line.startsWith('### ')) {
      // another top-level heading (language title, vNEXT placeholder, horizontal block end) closes the entry
      if (cur) entries.push({ heading: cur.heading, id: cur.id, body: trimBody(cur.lines) })
      cur = null
    } else if (cur) {
      cur.lines.push(line)
    }
  }
  if (cur) entries.push({ heading: cur.heading, id: cur.id, body: trimBody(cur.lines) })
  return entries
}

function trimBody(lines: string[]): string {
  const text = lines.join('\n').replace(/\n+---\s*$/, '')
  return text.replace(/^\s+|\s+$/g, '')
}

/**
 * Finds the entry for a tag version. A release tag has three segments (2026.11.12) while the
 * stamped heading shows all five (v2026.11.12.13.557); the third segment (commit of the year)
 * is unique, so the prefix identifies the entry. Nightly and Beta match the five-segment id exactly.
 */
export function findEntry(entries: Entry[], version: string): Entry | undefined {
  return entries.find((e) => e.id === version) ?? entries.find((e) => e.id.startsWith(`${version}.`))
}

export function buildReleaseNotes(markdown: string, version: string): string {
  const { en, de } = splitLanguages(markdown)
  const enEntry = findEntry(parseEntries(en), version)
  const deEntry = findEntry(parseEntries(de), version)
  const enText = enEntry && enEntry.body ? enEntry.body : NEUTRAL_EN
  const deText = deEntry && deEntry.body ? deEntry.body : NEUTRAL_DE
  return `## English\n\n${enText}\n\n---\n\n## Deutsch\n\n${deText}\n`
}

function main(argv: string[]): number {
  // usage: node release-notes.ts <changelog.md> <version> [output.md]
  const [file, version, out] = argv
  if (!file || !version) {
    console.error('usage: release-notes.ts <changelog.md> <version> [output.md]')
    return 2
  }
  let markdown: string
  try {
    markdown = readFileSync(file, 'utf-8')
  } catch {
    // A channel without a changelog file yet gets the neutral text, never a failed release.
    markdown = ''
  }
  let notes: string
  try {
    notes = markdown ? buildReleaseNotes(markdown, version) : `## English\n\n${NEUTRAL_EN}\n\n---\n\n## Deutsch\n\n${NEUTRAL_DE}\n`
  } catch (e) {
    console.error(`::error::${(e as Error).message}`)
    return 1
  }
  if (out) writeFileSync(out, notes)
  else process.stdout.write(notes)
  return 0
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
