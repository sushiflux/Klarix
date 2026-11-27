// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { buildReleaseNotes, parseEntries, splitLanguages, NEUTRAL_EN, NEUTRAL_DE } from './release-notes.ts'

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

test('a beta entry matches by its five-segment id and carries both languages', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.12.13.557')
  assert.match(notes, /^## English/)
  assert.match(notes, /Draw a rectangle with two clicks/)
  assert.match(notes, /Several small bugs fixed/)
  assert.match(notes, /## Deutsch/)
  assert.match(notes, /Ein Rechteck mit zwei Klicks/)
  assert.doesNotMatch(notes, /Fillets show a preview/)
  assert.doesNotMatch(notes, /Not stamped yet/)
})

test('a three-segment release version finds the stamped five-segment heading', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.11')
  assert.match(notes, /Fillets show a preview/)
  assert.match(notes, /Verrundungen zeigen eine Vorschau/)
})

test('a version prefix never matches a different commit', () => {
  const notes = buildReleaseNotes(SAMPLE, '2026.11.1')
  assert.ok(notes.includes(NEUTRAL_EN) && notes.includes(NEUTRAL_DE))
})

test('a missing entry yields the neutral text in both languages', () => {
  const notes = buildReleaseNotes(SAMPLE, '2030.1.1')
  assert.ok(notes.includes(NEUTRAL_EN))
  assert.ok(notes.includes(NEUTRAL_DE))
})

test('a file without anchors is rejected', () => {
  assert.throws(() => buildReleaseNotes('# Changelog\n\n## v2026.1.1\n', '2026.1.1'), /anchors/)
})
