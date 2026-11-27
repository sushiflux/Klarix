// Run with: node --test scripts/notices/
import test from 'node:test'
import assert from 'node:assert/strict'
import { classify } from './generate.ts'

test('plain permissive licences are fine', () => {
  for (const l of ['MIT', 'ISC', 'BSD-3-Clause', 'Apache-2.0', '0BSD', 'PostgreSQL', 'CC0-1.0']) assert.equal(classify(l), 'ok', l)
})

test('OR takes the best alternative, AND needs every part', () => {
  assert.equal(classify('(MIT OR GPL-3.0-only)'), 'ok')
  assert.equal(classify('MIT OR Apache-2.0'), 'ok')
  assert.equal(classify('(MIT AND GPL-3.0-only)'), 'disallowed')
  assert.equal(classify('MIT AND LGPL-3.0-or-later'), 'disallowed')
})

test('copyleft and unusual licences are not silently accepted', () => {
  assert.equal(classify('GPL-3.0-or-later'), 'disallowed')
  assert.equal(classify('GPL-2.0+'), 'disallowed')
  assert.equal(classify('AGPL-3.0-only'), 'disallowed')
  assert.equal(classify('LGPL-3.0-or-later'), 'disallowed')
  assert.equal(classify('MPL-2.0'), 'review')
  assert.equal(classify('SSPL-1.0'), 'disallowed')
})

test('missing or unknown licences fail', () => {
  assert.equal(classify(''), 'unknown')
  assert.equal(classify('SEE LICENSE IN LICENSE'), 'unknown')
  assert.equal(classify('UNLICENSED'), 'unknown')
})

test('an exception clause does not change the verdict', () => {
  assert.equal(classify('Apache-2.0 WITH LLVM-exception'), 'ok')
})

// Fonts that ship inside the app, the HTML manual and the manual PDFs must be listed with their OFL text; build-time tools must not be.
test('extra.json lists every shipped font and no build-time manual tool', async () => {
  const { readFileSync, existsSync } = await import('node:fs')
  const extra = JSON.parse(readFileSync(new URL('./extra.json', import.meta.url), 'utf-8')) as { components: Array<{ name: string; license: string }> }
  const names = extra.components.map((c) => c.name)
  for (const font of ['Inter', 'JetBrains Mono']) {
    const entry = extra.components.find((c) => c.name.startsWith(font))
    assert.ok(entry, `${font} is shipped (manual) but missing in extra.json`)
    assert.equal(entry.license, 'OFL-1.1')
  }
  assert.ok(existsSync(new URL('./licenses/OFL-1.1.txt', import.meta.url)), 'OFL-1.1 licence text missing')
  assert.ok(!names.some((n) => /^marked$/i.test(n)), 'marked is build-time only and must not be listed as shipped')
})
