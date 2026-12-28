// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createManifest, verifyHandover } from './desktop-handover.ts'

const script = fileURLToPath(new URL('./desktop-handover.ts', import.meta.url))
const TAG = 'v2026.12.14.0.123-nightly'
const run = (...args: string[]) => spawnSync(process.execPath, [script, ...args], { encoding: 'utf8' })

function withBuild(body: (dir: string, manifest: string, hash: string) => void): void {
  const root = mkdtempSync(join(tmpdir(), 'klarix-handover-'))
  try {
    const dir = join(root, 'publish')
    mkdirSync(join(dir, 'wwwroot', 'assets'), { recursive: true })
    writeFileSync(join(dir, 'Klarix.exe'), 'program')
    writeFileSync(join(dir, 'wwwroot', 'index.html'), '<html>')
    writeFileSync(join(dir, 'wwwroot', 'assets', 'app.js'), 'code')
    const manifest = join(root, 'publish-manifest.json')
    const written = run('write', dir, manifest, TAG)
    assert.equal(written.status, 0, written.stderr)
    body(dir, manifest, written.stdout.trim())
  } finally {
    rmSync(root, { recursive: true, force: true })
  }
}

test('the manifest names every file with "/" as separator, sorted, with size and hash', () => {
  withBuild((dir) => {
    const manifest = createManifest(dir, TAG)
    assert.equal(manifest.tag, TAG)
    assert.deepEqual(manifest.files.map((f) => f.path), ['Klarix.exe', 'wwwroot/assets/app.js', 'wwwroot/index.html'])
    assert.equal(manifest.files[0].size, 7)
    assert.match(manifest.files[0].sha256, /^[0-9a-f]{64}$/)
  })
})

test('untouched files pass, with and without the hash of the manifest', () => {
  withBuild((dir, manifest, hash) => {
    assert.deepEqual(verifyHandover(dir, manifest, TAG), [])
    assert.deepEqual(verifyHandover(dir, manifest, TAG, hash), [])
    const ok = run('verify', dir, manifest, TAG, hash)
    assert.equal(ok.status, 0, ok.stderr)
  })
})

test('a changed, additional, missing or renamed file is named', () => {
  withBuild((dir, manifest, hash) => {
    // the same length, so only the hash can tell
    writeFileSync(join(dir, 'Klarix.exe'), 'PROGRAM')
    writeFileSync(join(dir, 'version.dll'), 'planted')
    renameSync(join(dir, 'wwwroot', 'index.html'), join(dir, 'wwwroot', 'index2.html'))
    assert.deepEqual(verifyHandover(dir, manifest, TAG, hash).sort(), [
      'Klarix.exe was changed', 'version.dll was not handed over', 'wwwroot/index.html is missing', 'wwwroot/index2.html was not handed over',
    ])
    assert.equal(run('verify', dir, manifest, TAG, hash).status, 1)
  })
})

test('files and manifest exchanged together are refused by the hash of the manifest', () => {
  withBuild((dir, manifest, hash) => {
    writeFileSync(join(dir, 'Klarix.exe'), 'other program')
    run('write', dir, manifest, TAG)
    assert.deepEqual(verifyHandover(dir, manifest, TAG), [])
    assert.match(verifyHandover(dir, manifest, TAG, hash).join(), /the manifest has SHA-256/)
  })
})

test('the files of another tag, an empty expected hash and an empty folder are refused', () => {
  withBuild((dir, manifest) => {
    assert.match(verifyHandover(dir, manifest, 'v2026.12.14.0.124-nightly').join(), /were built for/)
    // an empty job output must not switch the check off
    assert.match(verifyHandover(dir, manifest, TAG, '').join(), /not a SHA-256/)
    assert.equal(run('verify', dir, manifest, TAG, '').status, 1)
    const empty = join(dir, '..', 'empty')
    mkdirSync(empty)
    assert.equal(run('write', empty, manifest, TAG).status, 1)
    assert.equal(run('verify', join(dir, 'missing'), manifest, TAG).status, 1)
    assert.equal(run('verify', dir).status, 2)
  })
})

test('a file name that means something to a command line is refused, when it is handed over and when it is taken over', () => {
  // vpk puts the names into a command line for cmd.exe, which replaces %NAME% even inside quotes
  for (const name of ['%COMSPEC%.dll', 'a & b.dll', 'a^b.dll', "a'b.dll", 'a;b.dll', 'a\uFF02b.dll', '-a.dll', ' a.dll', '@a.dll']) {
    withBuild((dir, manifest) => {
      writeFileSync(join(dir, 'wwwroot', name), 'x')
      assert.throws(() => createManifest(dir, TAG), /unexpected characters/, name)
      // a manifest that was not written by this script does not help either
      writeFileSync(manifest, JSON.stringify({ tag: TAG, files: [{ path: `wwwroot/${name}`, size: 1, sha256: '0'.repeat(64) }] }))
      const refused = run('verify', dir, manifest, TAG)
      assert.equal(refused.status, 1, name)
      assert.match(refused.stderr, /unexpected characters/, name)
    })
  }
})

test('a link in the folder is refused', (t) => {
  withBuild((dir, manifest, hash) => {
    try {
      symlinkSync(join(dir, 'Klarix.exe'), join(dir, 'link.exe'), 'file')
    } catch {
      t.skip('this account may not create links')
      return
    }
    assert.throws(() => verifyHandover(dir, manifest, TAG, hash), /neither a file nor a folder/)
    assert.equal(run('verify', dir, manifest, TAG, hash).status, 1)
  })
})
