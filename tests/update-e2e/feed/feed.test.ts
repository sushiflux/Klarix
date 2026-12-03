// Run with: node --test tests/update-e2e/feed/
import test from 'node:test'
import { readFileSync } from 'node:fs'
import assert from 'node:assert/strict'
import { buildFeed, SCENARIOS, NEW, OLD, BROKEN, CHAIN2, CHAIN3, DOWNGRADE, NEWER, LEGACY, TRANS, REPOSITORY } from './feed.ts'

// The tag shape of the app (UpdateCheckService.TagPattern) and its rule that nightly and beta tags have five segments.
const RE_TAG = /^v(\d{4}\.\d{1,2}\.\d+(?:\.\d+\.\d+)?)(?:-(nightly|beta))?$/

test('every scenario is a JSON array the app would accept', () => {
  for (const name of Object.keys(SCENARIOS)) {
    const list = JSON.parse(buildFeed(name))
    assert.ok(Array.isArray(list), name)
    assert.equal(list.length, SCENARIOS[name].length, name)
    for (const rel of list) {
      const m = RE_TAG.exec(rel.tag_name)
      assert.ok(m, `${name}: ${rel.tag_name}`)
      assert.equal(m[1].split('.').length, m[2] ? 5 : 3, `${name}: segments of ${rel.tag_name}`)
      assert.equal(rel.draft, false)
      assert.ok(rel.html_url.startsWith(`https://github.com/${REPOSITORY}/`), 'the link stays in the product repository')
      assert.ok(!Number.isNaN(Date.parse(rel.published_at)))
      assert.ok(rel.body.length < 20_000)
    }
  }
})

test('the scenarios list the newest build first, like the real API', () => {
  assert.deepEqual(JSON.parse(buildFeed('new')).map((r: { tag_name: string }) => r.tag_name), [NEW, OLD])
  assert.deepEqual(JSON.parse(buildFeed('broken')).map((r: { tag_name: string }) => r.tag_name), [BROKEN, NEW, OLD])
  assert.equal(buildFeed('none').trim(), '[]')
})

test('release notes carry both languages in the changelog layout', () => {
  const [first] = JSON.parse(buildFeed('new'))
  assert.match(first.body, /<a id="english"><\/a>/)
  assert.match(first.body, /<a id="deutsch"><\/a>/)
  assert.match(first.body, /## v2026\.12\.12\.0\.88 \(α\)/)
  assert.match(first.body, /Beispiel-Eintrag/)
})

test('a comma-separated tag list works and a bad tag is rejected', () => {
  const list = JSON.parse(buildFeed('v2026.12.20.0.7-beta, v2026.12.20'))
  assert.equal(list[0].prerelease, true)
  assert.equal(list[1].prerelease, false)
  assert.throws(() => buildFeed('v2026.12.20; rm -rf /'), /not a release tag/)
  assert.throws(() => buildFeed(' , '), /Unknown scenario/)
})

// The product's update order (backend/Versioning/VersionId.cs, CompareForUpdate) for two nightly builds: year, then the commit counter; the month is ignored.
const orderOf = (tag: string) => {
  const [year, , commit, prompts, lines] = tag.replace(/^v/, '').replace(/-(nightly|beta)$/, '').split('.').map(Number)
  return [year, commit, prompts, lines]
}
const compare = (a: string, b: string) => {
  const [x, y] = [orderOf(a), orderOf(b)]
  for (let i = 0; i < x.length; i += 1) if (x[i] !== y[i]) return Math.sign(x[i] - y[i])
  return 0
}

test('the downgrade scenario is a real downgrade under the product order, the newer and chain builds are real upgrades', () => {
  assert.equal(compare(DOWNGRADE, OLD), -1, 'DOWNGRADE is below the installed version')
  assert.equal(compare(OLD, NEW), -1)
  assert.equal(compare(NEW, BROKEN), -1)
  assert.equal(compare(NEW, CHAIN2), -1)
  assert.equal(compare(CHAIN2, CHAIN3), -1)
  assert.equal(compare(CHAIN3, NEWER), -1)
  assert.deepEqual(JSON.parse(buildFeed('chain3')).map((r: { tag_name: string }) => r.tag_name), [CHAIN3, CHAIN2, NEW, OLD])
})

test('the transition scenario offers the SQLite build above the last PostgreSQL release, and the tag is the one CI builds the old image from', () => {
  assert.equal(compare(LEGACY, TRANS), -1, 'TRANS is an upgrade from LEGACY')
  assert.deepEqual(JSON.parse(buildFeed('transition')).map((r: { tag_name: string }) => r.tag_name), [TRANS, LEGACY])
  // LAST_POSTGRES_TAG of the workflow and the fake legacy version must stay the same tag
  const workflow = readFileSync(new URL('../../../.github/workflows/ci.yml', import.meta.url), 'utf8')
  assert.equal(/^ {2}LAST_POSTGRES_TAG: (\S+)$/m.exec(workflow)?.[1], LEGACY)
})

test('the fake versions of the transition match scripts/lib.sh', () => {
  const lib = readFileSync(new URL('../scripts/lib.sh', import.meta.url), 'utf8')
  assert.ok(lib.includes(`E2E_T_ID="${TRANS.replace(/-nightly$/, '')}"`))
})
