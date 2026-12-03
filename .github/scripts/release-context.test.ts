// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { buildContext, checkVersionFile, parsePlatforms, parseTag, readableVersion } from './release-context.ts'

test('release tag: three segments, all four Docker tags', () => {
  const c = buildContext('v2026.11.12', '')
  assert.equal(c.channel, 'release')
  assert.equal(c.prerelease, false)
  assert.deepEqual(c.dockerTags, ['2026.11.12', 'latest', 'beta', 'nightly'])
  assert.equal(c.fileVersion, '2026.11.12')
  assert.equal(c.symbol, '')
})

test('beta tag: version tag plus beta only, never latest', () => {
  const c = buildContext('v2026.11.12.13.557-beta', 'Beta\n\nplatform: unraid')
  assert.equal(c.channel, 'beta')
  assert.equal(c.prerelease, true)
  assert.deepEqual(c.dockerTags, ['2026.11.12.13.557', 'beta'])
  assert.equal(c.symbol, 'β')
  assert.equal(c.buildImage, true)
  assert.equal(c.buildDesktop, false)
})

test('nightly tag: version tag plus nightly only', () => {
  const c = buildContext('v2026.11.12.13.557-nightly', '')
  assert.deepEqual(c.dockerTags, ['2026.11.12.13.557', 'nightly'])
  assert.equal(c.symbol, 'α')
  assert.equal(c.buildImage && c.buildDesktop, true)
})

test('tags that do not follow the scheme are rejected', () => {
  for (const t of ['v2026.0.38', 'v2026.13.1', 'v2026.11.12.13.557', 'v2026.11.12-beta', 'v2026.11.12.13.557-rc1', 'latest']) {
    assert.throws(() => parseTag(t), /does not match the version scheme/, t)
  }
})

test('platform line: lowercase list, all wins, unknown is an error', () => {
  assert.deepEqual(parsePlatforms('Nightly\n\nplatform: Unraid, Windows-Desktop'), ['unraid', 'windows-desktop'])
  assert.deepEqual(parsePlatforms('platform: docker, all'), ['all'])
  assert.deepEqual(parsePlatforms('no line here'), ['all'])
  assert.throws(() => parsePlatforms('platform: ios'), /Unknown platform/)
})

test('windows-desktop selects only the Windows program, linux has no job', () => {
  const c = buildContext('v2026.11.12', 'platform: windows-desktop, linux')
  assert.equal(c.buildImage, false)
  assert.equal(c.buildDesktop, true)
  assert.deepEqual(c.noJob, ['linux'])
})

test('windows-server (the removed IIS installer) is refused with a pointer to windows-desktop', () => {
  assert.throws(() => parsePlatforms('platform: windows-server'), /windows-server was removed \(2026-12-02\); use windows-desktop\./)
  assert.throws(() => buildContext('v2026.11.12', 'platform: unraid, windows-server'), /use windows-desktop/)
})

test('"windows all" and "all" build the image and the Windows program on nightly and release', () => {
  for (const tag of ['v2026.11.12', 'v2026.11.12.13.557-nightly']) {
    const all = buildContext(tag, '')
    assert.equal(all.buildImage, true, tag)
    assert.equal(all.buildDesktop, true, tag)
    assert.deepEqual(all.warnings, [], tag)
    const docker = buildContext(tag, 'platform: docker')
    assert.equal(docker.buildDesktop, false, tag)
  }
})

test('the Windows program has no Beta: "all" leaves it out with a note, asking for it by name is an error', () => {
  const all = buildContext('v2026.11.12.13.557-beta', '')
  assert.equal(all.buildImage, true)
  assert.equal(all.buildDesktop, false)
  assert.match(all.warnings.join(' '), /no Windows program/)
  assert.throws(() => buildContext('v2026.11.12.13.557-beta', 'platform: windows-desktop'), /no Beta channel/)
  assert.throws(() => buildContext('v2026.11.12.13.557-beta', 'platform: unraid, windows-desktop'), /no Beta channel/)
})

test('a platform line without any buildable target fails', () => {
  assert.throws(() => buildContext('v2026.11.12', 'platform: linux'), /selects nothing this repository builds \(jobs exist for unraid, docker and windows-desktop\)/)
})

test('version.txt must agree with the tag', () => {
  const rel = buildContext('v2026.11.12', '')
  assert.equal(checkVersionFile(rel, 'v2026.11.12\nv2026.11.12.13.557\n').error, undefined)
  assert.match(checkVersionFile(rel, 'v2026.11.11\nv2026.11.11.9.4\n').error ?? '', /line 1/)
  const beta = buildContext('v2026.11.12.13.557-beta', '')
  assert.equal(checkVersionFile(beta, 'v2026.11.12\r\nv2026.11.12.13.557\r\n').error, undefined)
  assert.match(checkVersionFile(beta, 'v2026.11.12\nv2026.11.12.13.558\n').error ?? '', /line 2/)
  assert.ok(checkVersionFile(beta, null).warning)
})

test('readable version: five segments, symbol only for pre-releases', () => {
  const rel = buildContext('v2026.11.12', '')
  assert.equal(readableVersion(rel, '2026.11.12.13.557'), 'v2026.11.12.13.557')
  const beta = buildContext('v2026.11.12.13.557-beta', '')
  assert.equal(readableVersion(beta, '2026.11.12.13.557'), 'v2026.11.12.13.557 (β)')
  const nightly = buildContext('v2026.11.12.13.557-nightly', '')
  assert.equal(readableVersion(nightly, ''), 'v2026.11.12.13.557 (α)')
})
