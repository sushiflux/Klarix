// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import {
  buildReleaseNotes,
  parseEntries,
  splitLanguages,
  NEUTRAL_EN,
  NEUTRAL_DE,
  RELEASE_NOTES_LIMIT,
} from './release-notes.ts'

const SAMPLE = `# Changelog

**[English](#english) · [Deutsch](#deutsch)**

---

<a id="english"></a>
## English

## vNEXT β

### Sketch
- ✨ **New:** Not stamped yet, must never be published.

## v2026.11.12.13.557 (β) · Unraid

### Sketch
- ✨ **New:** Draw a rectangle with two clicks.

### General
- 🔧 Several small bugs fixed.

## v2026.11.11.9.40

### Modeling
- 🔄 **Change:** Fillets show a preview.

---

<a id="deutsch"></a>
## Deutsch

## v2026.11.12.13.557 (β) · Unraid

### Skizze
- ✨ **Neu:** Ein Rechteck mit zwei Klicks zeichnen.

## v2026.11.11.9.40

### Modellieren
- 🔄 **Geändert:** Verrundungen zeigen eine Vorschau.
`

// A changelog with n entries (newest first); every entry carries a filler line of about 'lineLength' characters in each language.
function bigChangelog(count: number, lineLength: number): string {
  const filler = (i: number) => `- 🔄 **Change:** ${String(i).padStart(3, '0')} ${'x'.repeat(lineLength)}`
  const entry = (i: number, de: boolean) => `## v2026.12.${count - i}.0.${100 + count - i} (α)\n\n### ${de ? 'Allgemein' : 'General'}\n${filler(i)}\n`
  const block = (de: boolean) => Array.from({ length: count }, (_, i) => entry(i, de)).join('\n')
  return `# Changelog\n\n<a id="english"></a>\n## English\n\n${block(false)}\n<a id="deutsch"></a>\n## Deutsch\n\n${block(true)}`
}

const idsOf = (block: string) => parseEntries(block).map((e) => e.id)

test('splits the English and the German block by the anchors', () => {
  const { en, de } = splitLanguages(SAMPLE)
  assert.match(en, /Draw a rectangle/)
  assert.doesNotMatch(en, /Ein Rechteck/)
  assert.match(de, /Ein Rechteck/)
})

test('placeholder headings are not entries', () => {
  const { en } = splitLanguages(SAMPLE)
  const ids = parseEntries(en).map((e) => e.id)
  assert.deepEqual(ids, ['2026.11.12.13.557', '2026.11.11.9.40'])
})

test('the notes start with the version itself and carry both languages', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.12.13.557')
  assert.match(notes, /^<a id="english"><\/a>\n## English\n\n## v2026\.11\.12\.13\.557 \(β\) · Unraid\n/)
  assert.match(notes, /Draw a rectangle with two clicks/)
  assert.match(notes, /Several small bugs fixed/)
  assert.match(notes, /<a id="deutsch"><\/a>\n## Deutsch/)
  assert.match(notes, /Ein Rechteck mit zwei Klicks/)
  assert.doesNotMatch(notes, /Not stamped yet/)
})

test('the newest older entries of the channel follow, in both languages, newest first', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.12.13.557')
  assert.match(notes, /Fillets show a preview/)
  assert.match(notes, /Verrundungen zeigen eine Vorschau/)
  const { en, de } = splitLanguages(notes)
  assert.deepEqual(idsOf(en), ['2026.11.12.13.557', '2026.11.11.9.40'])
  assert.deepEqual(idsOf(de), ['2026.11.12.13.557', '2026.11.11.9.40'])
})

test('only the released version is visible on the page, the older entries are folded away in both languages', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.12.13.557')
  const visible = notes.replace(/<details>[\s\S]*?<\/details>/g, '')
  assert.deepEqual(visible.match(/^## v.*$/gm), ['## v2026.11.12.13.557 (β) · Unraid', '## v2026.11.12.13.557 (β) · Unraid'])
  assert.match(notes, /<details>\n<summary>Earlier versions<\/summary>\n\n## v2026\.11\.11\.9\.40\n[\s\S]*?\n\n<\/details>/)
  assert.match(notes, /<details>\n<summary>Frühere Versionen<\/summary>\n\n## v2026\.11\.11\.9\.40\n[\s\S]*?\n\n<\/details>/)
})

test('without older entries there is no empty fold', () => {
  assert.doesNotMatch(buildReleaseNotes(SAMPLE, '2026.11.11.9.40'), /<details>/)
})

test('entries newer than the version are not in its notes', () => {
  // The oldest entry as the released version: nothing follows it, and the newer beta must not appear.
  const notes = buildReleaseNotes(SAMPLE, '2026.11.11')
  const { en } = splitLanguages(notes)
  assert.deepEqual(idsOf(en), ['2026.11.11.9.40'])
  assert.doesNotMatch(notes, /Draw a rectangle/)
})

test('a three-segment release version finds the stamped five-segment heading', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.11')
  assert.match(notes, /Fillets show a preview/)
  assert.match(notes, /Verrundungen zeigen eine Vorschau/)
})

test('a version prefix never matches a different commit', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.1')
  assert.ok(notes.includes(NEUTRAL_EN) && notes.includes(NEUTRAL_DE))
  assert.doesNotMatch(notes, /Fillets show a preview/)
})

test('a missing entry yields the neutral text in both languages and nothing older', () => {
  const notes = buildReleaseNotes(SAMPLE, '2030.1.1')
  assert.ok(notes.includes(NEUTRAL_EN))
  assert.ok(notes.includes(NEUTRAL_DE))
  assert.doesNotMatch(notes, /Draw a rectangle/)
})

test('an entry without lines in one language shows the neutral text under its heading', () => {
  const md = SAMPLE.replace('### Skizze\n- ✨ **Neu:** Ein Rechteck mit zwei Klicks zeichnen.\n', '')
  const notes = buildReleaseNotes(md, '2026.11.12.13.557')
  const { de } = splitLanguages(notes)
  const [first] = parseEntries(de)
  assert.equal(first.id, '2026.11.12.13.557')
  assert.equal(first.body, NEUTRAL_DE)
})

test('a file without anchors is rejected', () => {
  assert.throws(() => buildReleaseNotes('# Changelog\n\n## v2026.1.1\n', '2026.1.1'), /anchors/)
})

test('the text never exceeds the limit, and only whole entries are cut off the end', () => {
  const md = bigChangelog(40, 400) // 40 entries of about 430 characters per language
  const notes = buildReleaseNotes(md, '2026.12.40')
  assert.ok(notes.length <= RELEASE_NOTES_LIMIT, `length ${notes.length}`)
  const { en, de } = splitLanguages(notes)
  const enIds = idsOf(en)
  assert.ok(enIds.length > 5 && enIds.length < 40, `entries: ${enIds.length}`)
  // the same entries in both languages, an unbroken run starting at the newest
  assert.deepEqual(idsOf(de), enIds)
  const all = idsOf(splitLanguages(md).en)
  assert.deepEqual(enIds, all.slice(0, enIds.length))
  // no entry is cut: every included entry still has its complete line
  for (const e of parseEntries(en)) assert.match(e.body, /x{400}$/)
  // adding one more entry would have crossed the limit
  const next = buildReleaseNotes(md, '2026.12.40', RELEASE_NOTES_LIMIT + 1000)
  assert.ok(idsOf(splitLanguages(next).en).length > enIds.length)
})

test('the limit parameter is respected exactly', () => {
  const md = bigChangelog(10, 100)
  const three = buildReleaseNotes(md, '2026.12.10', 1500)
  assert.ok(three.length <= 1500)
  const bigger = buildReleaseNotes(md, '2026.12.10', 1500 + 1)
  assert.ok(bigger.length <= 1501)
  const fewer = buildReleaseNotes(md, '2026.12.10', 600)
  assert.ok(idsOf(splitLanguages(fewer).en).length <= idsOf(splitLanguages(three).en).length)
})

test('the version own entry is always included, even when it alone exceeds the limit', () => {
  const md = bigChangelog(3, 2000)
  const notes = buildReleaseNotes(md, '2026.12.3', 500)
  const { en, de } = splitLanguages(notes)
  assert.deepEqual(idsOf(en), ['2026.12.3.0.103'])
  assert.deepEqual(idsOf(de), ['2026.12.3.0.103'])
  assert.ok(notes.length > 500)
})

test('the notes can be read back: language anchors and one stamped heading per entry', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.12.13.557')
  const anchors = notes.split('\n').filter((l) => /^<a id="(english|deutsch)"><\/a>$/.test(l))
  assert.deepEqual(anchors, ['<a id="english"></a>', '<a id="deutsch"></a>'])
  const { en, de } = splitLanguages(notes)
  assert.equal(parseEntries(en).length, 2)
  assert.equal(parseEntries(de).length, 2)
})

test('the real nightly changelog of this repository produces notes within the limit', () => {
  const md = readFileSync(fileURLToPath(new URL('../../CHANGELOG.nightly.md', import.meta.url)), 'utf8')
  const first = parseEntries(splitLanguages(md).en)[0]
  const notes = buildReleaseNotes(md, first.id)
  assert.ok(notes.length <= RELEASE_NOTES_LIMIT, `length ${notes.length}`)
  assert.equal(idsOf(splitLanguages(notes).en)[0], first.id)
})
