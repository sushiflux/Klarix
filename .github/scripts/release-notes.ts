// Builds the GitHub release body from a bilingual customer changelog (format: see CHANGELOG.md): the entry of the released version
// followed by the newest older entries of the same channel, whole entries only, English and German, in the changelog layout (language
// anchors, one `## v<version>` heading per entry), so the app's own changelog parser reads it back. The update window of the app shows
// these entries ("what is new since the installed version"). On the release page they are folded away (<details>), so a reader sees only
// the released version; the parser skips the lines of the fold, also in the versions already installed. The app cuts release notes at 20 000 characters, so the body stays
// below RELEASE_NOTES_LIMIT and never ends in the middle of an entry.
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

/** The app cuts release notes at 20 000 characters (UpdateCheckService.MaxNotesChars); the body keeps a margin below that. */
export const RELEASE_NOTES_LIMIT = 19_000

const RE_ENTRY_HEADING = /^## v(\d[\d.]*)(?: \([αβ]\))?(?: · .*)?\s*$/
// The lines render() folds the older entries with; like the app's parser, reading the notes back ignores them.
const RE_FOLD = /^(<details>|<summary>.*<\/summary>|<\/details>)$/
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
    if (RE_FOLD.test(line)) continue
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

/** One entry in both languages: the stamped heading and the trimmed body of each language block. */
interface EntryPair {
  en: { heading: string; text: string }
  de: { heading: string; text: string }
}

function renderLanguage(anchor: string, title: string, olderLabel: string, parts: { heading: string; text: string }[]): string {
  const [own, ...older] = parts.map((p) => `${p.heading}\n\n${p.text}`)
  // The blank lines around the entries are needed: without them GitHub shows the Markdown inside <details> as plain text.
  const fold = older.length > 0 ? `\n\n<details>\n<summary>${olderLabel}</summary>\n\n${older.join('\n\n')}\n\n</details>` : ''
  return `<a id="${anchor}"></a>\n## ${title}\n\n${own}${fold}`
}

function render(pairs: EntryPair[]): string {
  return (
    renderLanguage('english', 'English', 'Earlier versions', pairs.map((p) => p.en)) +
    '\n\n---\n\n' +
    renderLanguage('deutsch', 'Deutsch', 'Frühere Versionen', pairs.map((p) => p.de)) +
    '\n'
  )
}

/**
 * The release notes of one version: its own entry first, then the entries that follow it in the file (older ones, newest first)
 * for as long as the whole text stays within `limit` characters. An entry is added whole in both languages or not at all, and the
 * first one that does not fit ends the list, so the entries stay one unbroken run. The version's own entry is always included, even
 * when it alone exceeds the limit: the notes must say what this version brings. Without an entry for the version the notes carry
 * the neutral text in both languages and nothing else (there is no point to attach older entries to).
 */
export function buildReleaseNotes(markdown: string, version: string, limit: number = RELEASE_NOTES_LIMIT): string {
  const { en, de } = splitLanguages(markdown)
  const enEntries = parseEntries(en)
  const deEntries = parseEntries(de)
  const own = findEntry(enEntries, version) ?? findEntry(deEntries, version)
  if (!own) {
    return `## English\n\n${NEUTRAL_EN}\n\n---\n\n## Deutsch\n\n${NEUTRAL_DE}\n`
  }

  // An entry missing in one language, or without lines, shows the neutral text there under the heading of the other language.
  const pairOf = (e: Entry): EntryPair => {
    const enE = enEntries.find((x) => x.id === e.id)
    const deE = deEntries.find((x) => x.id === e.id)
    return {
      en: { heading: (enE ?? e).heading, text: enE && enE.body ? enE.body : NEUTRAL_EN },
      de: { heading: (deE ?? e).heading, text: deE && deE.body ? deE.body : NEUTRAL_DE },
    }
  }

  // The older entries are the ones after the version's own in the English block; the German block is matched by id.
  const ownIndex = enEntries.findIndex((x) => x.id === own.id)
  const older = ownIndex >= 0 ? enEntries.slice(ownIndex + 1) : []
  const pairs: EntryPair[] = [pairOf(own)]
  for (const e of older) {
    const candidate = [...pairs, pairOf(e)]
    if (render(candidate).length > limit) break
    pairs.push(pairOf(e))
  }
  return render(pairs)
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
  if (notes.length > RELEASE_NOTES_LIMIT) {
    // Only the version's own entry can exceed the limit; it is shipped whole and the app will cut the text at its own limit.
    console.error(`::warning::The release notes have ${notes.length} characters (limit ${RELEASE_NOTES_LIMIT}): the entry of ${version} alone is longer.`)
  }
  if (out) writeFileSync(out, notes)
  else process.stdout.write(notes)
  return 0
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
