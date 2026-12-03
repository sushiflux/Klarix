// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { createHash } from 'node:crypto'
import { mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { spawnSync } from 'node:child_process'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { checkReleaseFolder, compareUpload, localPackInfo, packInfo, sha256File } from './desktop-release.ts'
import type { PackInfo } from './desktop-release.ts'

const script = fileURLToPath(new URL('./desktop-release.ts', import.meta.url))
const fixture = JSON.parse(readFileSync(fileURLToPath(new URL('../../tests/fixtures/desktop-pack-versions.json', import.meta.url)), 'utf-8')) as {
  valid: Array<{ tag: string; channel: string; packVersion: string; packageChannel: string; fullPackage: string }>
  refused: string[]
}

// ---------------------------------------------------------------- tag -> pack (the table shared with the C# tests)

test('every row of the shared example table maps to its pack version, channel and package name', () => {
  assert.ok(fixture.valid.length >= 4)
  for (const row of fixture.valid) {
    const info = packInfo(row.tag)
    assert.equal(info.channel, row.channel, row.tag)
    assert.equal(info.packVersion, row.packVersion, row.tag)
    assert.equal(info.packageChannel, row.packageChannel, row.tag)
    assert.equal(info.fullPackage, row.fullPackage, row.tag)
  }
})

test('every tag shape of the table that has no package is refused', () => {
  assert.ok(fixture.refused.length >= 10)
  for (const tag of fixture.refused) assert.throws(() => packInfo(tag), /Tag "/, JSON.stringify(tag))
})

test('the two example rows of the contract', () => {
  assert.equal(packInfo('v2026.12.20').packVersion, '2026.12.20')
  assert.equal(packInfo('v2026.12.14.0.123-nightly').packVersion, '2026.12.14-alpha.0.123')
})

test('a Beta tag gets its own refusal', () => {
  assert.throws(() => packInfo('v2026.12.14.0.123-beta'), /no Beta channel/)
})

test('file names come from the tag: setup, hash file, full package, feed, build result', () => {
  const nightly = packInfo('v2026.12.14.0.123-nightly')
  assert.equal(nightly.setup, 'Klarix-Setup-v2026.12.14.0.123-nightly.exe')
  assert.equal(nightly.setupHash, 'Klarix-Setup-v2026.12.14.0.123-nightly.exe.sha256')
  assert.equal(nightly.fullPackage, 'Klarix-2026.12.14-alpha.0.123-nightly-full.nupkg')
  assert.equal(nightly.feed, 'releases.nightly.json')
  assert.deepEqual(nightly.files, [nightly.fullPackage, nightly.setup, nightly.setupHash, 'build-result.json', nightly.feed].sort())
  const release = packInfo('v2026.12.20')
  assert.equal(release.setup, 'Klarix-Setup-v2026.12.20.exe')
  assert.equal(release.feed, 'releases.release.json')
})

test('a local build is named after the id of version.txt, with channel dev', () => {
  const info = localPackInfo('v2026.12.13\nv2026.12.13.0.80\n')
  assert.equal(info.channel, 'dev')
  assert.equal(info.packVersion, '2026.12.13-alpha.0.80')
  assert.equal(info.tag, 'v2026.12.13.0.80-dev')
  assert.equal(info.fullPackage, 'Klarix-2026.12.13-alpha.0.80-dev-full.nupkg')
  assert.throws(() => localPackInfo('v2026.12.13\nnot-an-id\n'), /five-segment id/)
  // a dev tag is never a release tag
  assert.throws(() => packInfo('v2026.12.13.0.80-dev'), /not a tag the Windows program is built from/)
})

// ---------------------------------------------------------------- the publishing gate

function sample(tag: string): { dir: string; info: PackInfo; feedPath: string; nupkgPath: string } {
  const info = packInfo(tag)
  const dir = mkdtempSync(join(tmpdir(), 'klarix-desktop-release-'))
  const setupBytes = Buffer.from('setup bytes of ' + tag)
  const nupkgBytes = Buffer.from('package bytes of ' + tag)
  writeFileSync(join(dir, info.setup), setupBytes)
  writeFileSync(join(dir, info.setupHash), `${createHash('sha256').update(setupBytes).digest('hex')}  ${info.setup}\n`)
  const nupkgPath = join(dir, info.fullPackage)
  writeFileSync(nupkgPath, nupkgBytes)
  const feedPath = join(dir, info.feed)
  writeFileSync(
    feedPath,
    JSON.stringify({
      Assets: [
        {
          PackageId: 'Klarix',
          Version: info.packVersion,
          Type: 'Full',
          FileName: info.fullPackage,
          // Velopack writes the hashes in upper case
          SHA1: createHash('sha1').update(nupkgBytes).digest('hex').toUpperCase(),
          SHA256: createHash('sha256').update(nupkgBytes).digest('hex').toUpperCase(),
          Size: nupkgBytes.length,
        },
      ],
    }),
  )
  writeFileSync(join(dir, 'build-result.json'), JSON.stringify({ tag, channel: info.channel, packVersion: info.packVersion, setup: info.setup }))
  return { dir, info, feedPath, nupkgPath }
}

function withSample(tag: string, body: (s: ReturnType<typeof sample>) => void): void {
  const s = sample(tag)
  try {
    body(s)
  } finally {
    rmSync(s.dir, { recursive: true, force: true })
  }
}

function editFeed(path: string, change: (feed: { Assets: Array<Record<string, unknown>> }) => void): void {
  const feed = JSON.parse(readFileSync(path, 'utf-8')) as { Assets: Array<Record<string, unknown>> }
  change(feed)
  writeFileSync(path, JSON.stringify(feed))
}

for (const tag of ['v2026.12.14.0.123-nightly', 'v2026.12.20']) {
  test(`a correct release folder passes the gate (${tag})`, () => {
    withSample(tag, (s) => assert.deepEqual(checkReleaseFolder(s.dir, tag), []))
  })
}

test('the gate refuses a folder of another tag (names from the tag)', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    const problems = checkReleaseFolder(s.dir, 'v2026.12.14.0.124-nightly')
    assert.ok(problems.some((p) => /missing file Klarix-Setup-v2026\.12\.14\.0\.124-nightly\.exe/.test(p)), problems.join('\n'))
    assert.ok(problems.some((p) => /unexpected file Klarix-Setup-v2026\.12\.14\.0\.123-nightly\.exe/.test(p)))
  })
})

test('the gate refuses a beta tag and a malformed one', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    assert.match(checkReleaseFolder(s.dir, 'v2026.12.14.0.123-beta').join(' '), /no Beta channel/)
    assert.match(checkReleaseFolder(s.dir, 'nightly').join(' '), /not a tag/)
  })
})

test('tampered sample: setup renamed', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    renameSync(join(s.dir, s.info.setup), join(s.dir, 'Klarix-Setup-nightly.exe'))
    const problems = checkReleaseFolder(s.dir, s.info.tag)
    assert.ok(problems.some((p) => p.startsWith('missing file Klarix-Setup-v2026')), problems.join('\n'))
    assert.ok(problems.some((p) => p.startsWith('unexpected file Klarix-Setup-nightly.exe')))
  })
})

test('tampered sample: an extra file and a missing file', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    writeFileSync(join(s.dir, 'Klarix-win-Portable.zip'), 'x')
    rmSync(join(s.dir, 'build-result.json'))
    const problems = checkReleaseFolder(s.dir, s.info.tag)
    assert.ok(problems.includes('missing file build-result.json'), problems.join('\n'))
    assert.ok(problems.some((p) => p.startsWith('unexpected file Klarix-win-Portable.zip')))
  })
})

test('tampered sample: a subfolder is not allowed', () => {
  withSample('v2026.12.20', (s) => {
    mkdirSync(join(s.dir, 'extra'))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => p.startsWith('unexpected file extra/')))
  })
})

test('tampered sample: package size in the feed differs', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    editFeed(s.feedPath, (f) => (f.Assets[0].Size = 12345))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /Size is 12345, the package has/.test(p)))
  })
})

test('tampered sample: package changed after the feed was written (hash differs)', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    writeFileSync(s.nupkgPath, Buffer.from('package bytes of v2026.12.14.0.123-nightly')) // same size
    editFeed(s.feedPath, (f) => (f.Assets[0].SHA256 = 'A'.repeat(64)))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /SHA256 does not match the package/.test(p)))
  })
})

test('tampered sample: the SHA-1 of the feed differs', () => {
  withSample('v2026.12.20', (s) => {
    editFeed(s.feedPath, (f) => (f.Assets[0].SHA1 = 'B'.repeat(40)))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /SHA1 does not match/.test(p)))
  })
})

test('tampered sample: two full packages in the feed', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    editFeed(s.feedPath, (f) => f.Assets.push({ ...f.Assets[0], Version: '2026.12.13-alpha.0.80' }))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /exactly one asset of type Full and nothing else \(found 2/.test(p)))
  })
})

test('tampered sample: a delta package next to the full one', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    editFeed(s.feedPath, (f) => f.Assets.push({ ...f.Assets[0], Type: 'Delta', FileName: 'Klarix-2026.12.14-alpha.0.123-nightly-delta.nupkg' }))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /exactly one asset of type Full and nothing else/.test(p)))
  })
})

test('tampered sample: an empty feed', () => {
  withSample('v2026.12.20', (s) => {
    editFeed(s.feedPath, (f) => (f.Assets = []))
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /exactly one asset of type Full/.test(p)))
  })
})

test('tampered sample: wrong version, wrong package id, wrong file name in the feed', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    editFeed(s.feedPath, (f) => {
      f.Assets[0].Version = '2026.12.14-alpha.0.124'
      f.Assets[0].PackageId = 'Other'
      f.Assets[0].FileName = 'Klarix-2026.12.14-alpha.0.124-nightly-full.nupkg'
    })
    const problems = checkReleaseFolder(s.dir, s.info.tag)
    assert.ok(problems.some((p) => /Version is "2026\.12\.14-alpha\.0\.124", expected "2026\.12\.14-alpha\.0\.123"/.test(p)), problems.join('\n'))
    assert.ok(problems.some((p) => /PackageId is "Other"/.test(p)))
    assert.ok(problems.some((p) => /FileName is/.test(p)))
  })
})

test('tampered sample: the feed is not JSON or has no Assets list', () => {
  withSample('v2026.12.20', (s) => {
    writeFileSync(s.feedPath, 'not json')
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /is not valid JSON/.test(p)))
    writeFileSync(s.feedPath, '{"assets":[]}')
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /has no "Assets" list/.test(p)))
  })
})

test('tampered sample: the setup changed after its hash file was written', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    writeFileSync(join(s.dir, s.info.setup), 'a different setup')
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /holds [0-9a-f]{64} but the setup hashes to/.test(p)))
  })
})

test('tampered sample: the hash file names another file or has the wrong shape', () => {
  withSample('v2026.12.20', (s) => {
    const hash = sha256File(join(s.dir, s.info.setup))
    writeFileSync(join(s.dir, s.info.setupHash), `${hash}  other.exe\n`)
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /names other\.exe, expected/.test(p)))
    writeFileSync(join(s.dir, s.info.setupHash), `${hash} ${s.info.setup}\n`) // one space
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /is not "<sha256>  <file name>"/.test(p)))
    writeFileSync(join(s.dir, s.info.setupHash), `${hash.toUpperCase()}  ${s.info.setup}\n`) // upper case
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /is not "<sha256>  <file name>"/.test(p)))
  })
})

test('tampered sample: build-result.json disagrees with the tag', () => {
  withSample('v2026.12.14.0.123-nightly', (s) => {
    writeFileSync(join(s.dir, 'build-result.json'), JSON.stringify({ tag: s.info.tag, channel: 'release', packVersion: '2026.12.14', setup: s.info.setup }))
    const problems = checkReleaseFolder(s.dir, s.info.tag)
    assert.ok(problems.some((p) => /build-result\.json: channel is "release", expected "nightly"/.test(p)), problems.join('\n'))
    assert.ok(problems.some((p) => /build-result\.json: packVersion is "2026\.12\.14", expected "2026\.12\.14-alpha\.0\.123"/.test(p)))
    writeFileSync(join(s.dir, 'build-result.json'), '{')
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => /build-result\.json is not valid JSON/.test(p)))
  })
})

test('tampered sample: an empty file', () => {
  withSample('v2026.12.20', (s) => {
    writeFileSync(join(s.dir, s.info.setup), '')
    assert.ok(checkReleaseFolder(s.dir, s.info.tag).some((p) => p === `${s.info.setup} is empty`))
  })
})

test('a local (dev) release folder is checked with --local only', () => {
  const info = localPackInfo('v2026.12.13\nv2026.12.13.0.80\n')
  const dir = mkdtempSync(join(tmpdir(), 'klarix-desktop-release-'))
  try {
    const nupkg = Buffer.from('p')
    writeFileSync(join(dir, info.setup), 's')
    writeFileSync(join(dir, info.setupHash), `${createHash('sha256').update('s').digest('hex')}  ${info.setup}\n`)
    writeFileSync(join(dir, info.fullPackage), nupkg)
    writeFileSync(
      join(dir, info.feed),
      JSON.stringify({ Assets: [{ PackageId: 'Klarix', Version: info.packVersion, Type: 'Full', FileName: info.fullPackage, SHA256: createHash('sha256').update(nupkg).digest('hex'), Size: 1 }] }),
    )
    writeFileSync(join(dir, 'build-result.json'), JSON.stringify({ tag: info.tag, channel: 'dev', packVersion: info.packVersion, setup: info.setup }))
    assert.deepEqual(checkReleaseFolder(dir, info.tag, { local: true }), [])
    assert.match(checkReleaseFolder(dir, info.tag).join(' '), /not a tag the Windows program is built from/)
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
})

// ---------------------------------------------------------------- the command line (what the workflow and build.ps1 call)

test('command line: pack-version prints JSON, a beta tag exits 1', () => {
  const ok = spawnSync(process.execPath, [script, 'pack-version', 'v2026.12.14.0.123-nightly'], { encoding: 'utf8' })
  assert.equal(ok.status, 0)
  assert.equal(JSON.parse(ok.stdout).packVersion, '2026.12.14-alpha.0.123')
  const beta = spawnSync(process.execPath, [script, 'pack-version', 'v2026.12.14.0.123-beta'], { encoding: 'utf8' })
  assert.equal(beta.status, 1)
  assert.match(beta.stderr, /::error::.*no Beta channel/)
  assert.equal(spawnSync(process.execPath, [script], { encoding: 'utf8' }).status, 2)
})

test('command line: check passes a good folder and fails with one error line per problem on a tampered one', () => {
  withSample('v2026.12.20', (s) => {
    const good = spawnSync(process.execPath, [script, 'check', s.dir, s.info.tag], { encoding: 'utf8' })
    assert.equal(good.status, 0, good.stderr)
    writeFileSync(join(s.dir, 'extra.txt'), 'x')
    const bad = spawnSync(process.execPath, [script, 'check', s.dir, s.info.tag], { encoding: 'utf8' })
    assert.equal(bad.status, 1)
    assert.match(bad.stderr, /::error::Windows program release: unexpected file extra\.txt/)
  })
})

// ---------------------------------------------------------------- what a draft release holds after the upload

function uploaded(): { dir: string; files: Array<{ path: string }>; remote: Array<{ name: string; size: number; state: string; digest: string }> } {
  const dir = mkdtempSync(join(tmpdir(), 'klarix-upload-'))
  const files = ['a.exe', 'b.nupkg', 'releases.nightly.json'].map((n, i) => {
    writeFileSync(join(dir, n), `content ${i}`)
    return { path: join(dir, n) }
  })
  const remote = files.map((f, i) => ({
    name: ['a.exe', 'b.nupkg', 'releases.nightly.json'][i],
    size: Buffer.byteLength(`content ${i}`),
    state: 'uploaded',
    digest: 'sha256:' + createHash('sha256').update(`content ${i}`).digest('hex'),
  }))
  return { dir, files, remote }
}

test('upload check: the same names, sizes and SHA-256 pass', () => {
  const u = uploaded()
  try {
    assert.deepEqual(compareUpload(u.files, u.remote), { problems: [], needDownload: [] })
  } finally {
    rmSync(u.dir, { recursive: true, force: true })
  }
})

test('upload check: a missing, an extra, a resized and a changed asset are all found', () => {
  const u = uploaded()
  try {
    const remote = u.remote.slice(1).map((r) => ({ ...r })) // a.exe missing
    remote.push({ name: 'stray.zip', size: 1, state: 'uploaded', digest: 'sha256:' + 'a'.repeat(64) })
    remote[0].size = 999 // b.nupkg resized
    remote[1].digest = 'sha256:' + 'c'.repeat(64) // releases json changed
    const problems = compareUpload(u.files, remote).problems.join('\n')
    assert.match(problems, /a\.exe is not on the release/)
    assert.match(problems, /stray\.zip is on the release but was not uploaded/)
    assert.match(problems, /b\.nupkg: the release has 999 bytes/)
    assert.match(problems, /releases\.nightly\.json: the release reports SHA-256 c{64}/)
  } finally {
    rmSync(u.dir, { recursive: true, force: true })
  }
})

test('upload check: an asset that is not "uploaded" fails', () => {
  const u = uploaded()
  try {
    u.remote[0].state = 'starter'
    assert.match(compareUpload(u.files, u.remote).problems.join('\n'), /a\.exe is in state "starter"/)
  } finally {
    rmSync(u.dir, { recursive: true, force: true })
  }
})

test('upload check: without a digest from the API the downloaded copy decides', () => {
  const u = uploaded()
  const downloads = mkdtempSync(join(tmpdir(), 'klarix-download-'))
  try {
    const remote = u.remote.map((r) => ({ ...r, digest: null as string | null }))
    // nothing downloaded yet: every asset needs its copy
    const first = compareUpload(u.files, remote)
    assert.deepEqual(first.problems, [])
    assert.deepEqual(first.needDownload, ['a.exe', 'b.nupkg', 'releases.nightly.json'])
    // all downloaded and equal
    for (const [i, name] of ['a.exe', 'b.nupkg', 'releases.nightly.json'].entries()) writeFileSync(join(downloads, name), `content ${i}`)
    assert.deepEqual(compareUpload(u.files, remote, downloads), { problems: [], needDownload: [] })
    // one downloaded copy differs
    writeFileSync(join(downloads, 'b.nupkg'), 'content X')
    assert.match(compareUpload(u.files, remote, downloads).problems.join('\n'), /b\.nupkg: the downloaded copy has SHA-256/)
  } finally {
    rmSync(u.dir, { recursive: true, force: true })
    rmSync(downloads, { recursive: true, force: true })
  }
})

test('command line: verify-upload exits 0, 1 and 3', () => {
  const u = uploaded()
  try {
    const remotePath = join(u.dir, 'remote.json')
    const args = (extra: string[] = []) => [script, 'verify-upload', '--remote', remotePath, ...extra, '--', ...u.files.map((f) => f.path)]
    writeFileSync(remotePath, JSON.stringify(u.remote))
    assert.equal(spawnSync(process.execPath, args(), { encoding: 'utf8' }).status, 0)
    writeFileSync(remotePath, JSON.stringify(u.remote.map((r) => ({ ...r, digest: null }))))
    const needs = spawnSync(process.execPath, args(), { encoding: 'utf8' })
    assert.equal(needs.status, 3)
    assert.match(needs.stdout, /need-download: a\.exe/)
    writeFileSync(remotePath, JSON.stringify(u.remote.map((r) => ({ ...r, size: 1 }))))
    assert.equal(spawnSync(process.execPath, args(), { encoding: 'utf8' }).status, 1)
  } finally {
    rmSync(u.dir, { recursive: true, force: true })
  }
})
