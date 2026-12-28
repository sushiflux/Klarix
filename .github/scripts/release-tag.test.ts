// Run with: node --test .github/scripts/
// One table of tags, run through every reader of a release tag: the shared parser, release-context.ts and desktop-release.ts.
import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { packInfo } from './desktop-release.ts'
import { buildContext, parseTag } from './release-context.ts'
import { parseReleaseTag } from './release-tag.ts'

const VALID: Array<{ tag: string; channel: 'release' | 'beta' | 'nightly'; version: string }> = [
  { tag: 'v2026.12.20', channel: 'release', version: '2026.12.20' },
  { tag: 'v2026.1.0', channel: 'release', version: '2026.1.0' },
  { tag: 'v2026.12.999999999', channel: 'release', version: '2026.12.999999999' },
  { tag: 'v2026.12.14.0.123-nightly', channel: 'nightly', version: '2026.12.14.0.123' },
  { tag: 'v2027.3.7.15.1204-nightly', channel: 'nightly', version: '2027.3.7.15.1204' },
  { tag: 'v2026.12.14.0.123-beta', channel: 'beta', version: '2026.12.14.0.123' },
]

const REFUSED = [
  // number of segments and suffix do not belong together
  'v2026.12.14.0.123', 'v2026.12.20-nightly', 'v2026.12.20-beta', 'v2026.12', 'v2026.12.14.0-nightly', 'v2026.12.14.0.1.2-nightly',
  // unknown or misspelled suffix
  'v2026.12.14.0.123-rc1', 'v2026.12.20-rc1', 'v2026.12.14.0.123-dev', 'v2026.12.14.0.123-Nightly', 'v2026.12.14.0.123-nightly.1', 'v2026.12.14.0.123nightly',
  // month outside 1 to 12, leading zeros, too long numbers, a year without four digits
  'v2026.0.38', 'v2026.13.1', 'v2026.01.5', 'v2026.12.020', 'v2026.12.14.00.123-nightly', 'v2026.12.14.0.0123-beta', 'v2026.12.1000000000', 'v26.12.20', 'v02026.12.20',
  // the "v" and everything around the tag
  '2026.12.20', 'V2026.12.20', 'vv2026.12.20', ' v2026.12.20', 'v2026.12.20 ', 'v2026.12.20\n', 'v2026.12.14.0.123-nightly\n', '\nv2026.12.20', 'refs/tags/v2026.12.20',
  // no plain digits, other text
  'v2026.12.2٣', 'v2026.12.-1', 'v2026.12.1e3', 'v2026,12,20', 'latest', 'nightly', 'v', '',
]

test('the shared parser, release-context and desktop-release accept the same tags', () => {
  for (const { tag, channel, version } of VALID) {
    const parsed = parseReleaseTag(tag)
    assert.deepEqual(parsed, { tag, channel, version, segments: version.split('.') }, tag)
    assert.deepEqual(parseTag(tag), { channel, version }, tag)
    assert.equal(buildContext(tag, '').channel, channel, tag)
    // a Beta is a valid tag for which no Windows program exists: refused with its own message, never as an unknown tag
    if (channel === 'beta') assert.throws(() => packInfo(tag), /no Beta channel/, tag)
    else assert.equal(packInfo(tag).channel, channel, tag)
  }
})

test('the shared parser, release-context and desktop-release refuse the same tags', () => {
  for (const tag of REFUSED) {
    const label = JSON.stringify(tag)
    assert.equal(parseReleaseTag(tag), undefined, label)
    assert.throws(() => parseTag(tag), /does not match the version scheme/, label)
    assert.throws(() => packInfo(tag), /not a tag the Windows program is built from/, label)
  }
})

test('both readers agree with the example table of the C# code', () => {
  const fixture = JSON.parse(readFileSync(fileURLToPath(new URL('../../tests/fixtures/desktop-pack-versions.json', import.meta.url)), 'utf-8')) as {
    valid: Array<{ tag: string; channel: string }>
    refused: string[]
  }
  for (const row of fixture.valid) assert.equal(parseTag(row.tag).channel, row.channel, row.tag)
  for (const tag of fixture.refused) {
    // the only tags without a package that are release tags at all are the Betas
    assert.ok(parseReleaseTag(tag) === undefined || parseReleaseTag(tag)?.channel === 'beta', JSON.stringify(tag))
  }
})

test('no other script of the pipeline has a tag pattern of its own', () => {
  const dir = fileURLToPath(new URL('.', import.meta.url))
  for (const name of readdirSync(dir).filter((n) => n.endsWith('.ts') && !n.endsWith('.test.ts') && n !== 'release-tag.ts')) {
    assert.doesNotMatch(readFileSync(dir + name, 'utf-8'), /\(nightly\|beta\)|\(beta\|nightly\)/, name)
  }
})
