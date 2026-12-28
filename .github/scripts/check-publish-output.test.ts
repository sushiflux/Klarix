// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { findForbidden, findForbiddenFiles, findMissingSqlite, listZipEntries } from './check-publish-output.ts'

test('a clean publish list passes', () => {
  const files = ['Klarix.Api.dll', 'Microsoft.EntityFrameworkCore.Sqlite.dll', 'Microsoft.EntityFrameworkCore.dll', 'Microsoft.IdentityModel.Tokens.dll', 'runtimes/linux-x64/native/libsodium.so']
  assert.deepEqual(findForbidden(files), [])
})

test('SqlClient, provider, identity client and SNI files are found', () => {
  const files = [
    'Microsoft.Data.SqlClient.dll',
    'runtimes/win-x64/native/Microsoft.Data.SqlClient.SNI.x64.dll',
    'Microsoft.EntityFrameworkCore.SqlServer.dll',
    'Microsoft.Identity.Client.dll',
    'Microsoft.Identity.Client.NativeInterop.dll',
    'Azure.Identity.dll',
    'Klarix.Api.dll',
  ]
  const found = findForbidden(files).map((f) => f.path)
  assert.deepEqual(found, files.slice(0, 6))
})

test('Windows separators and upper case are handled', () => {
  assert.equal(findForbidden([String.raw`publish\backend\MICROSOFT.DATA.SQLCLIENT.dll`]).length, 1)
})

// The command line as CI uses it (file list on stdin, as for the Docker image): exit code and the explanation people see in the log
const script = fileURLToPath(new URL('./check-publish-output.ts', import.meta.url))

test('the command line fails with an explanation when SqlClient components are listed', () => {
  const run = spawnSync(process.execPath, [script, '-'], { input: '/app/Klarix.Api.dll\n/app/Microsoft.Data.SqlClient.dll\n', encoding: 'utf8' })
  assert.equal(run.status, 1)
  assert.match(run.stderr, /Microsoft\.Data\.SqlClient/)
  assert.match(run.stderr, /SQLite only/)
})

test('the command line passes a clean list', () => {
  const run = spawnSync(process.execPath, [script, '-'], { input: '/app/Klarix.Api.dll\n/app/Microsoft.EntityFrameworkCore.Sqlite.dll\n', encoding: 'utf8' })
  assert.equal(run.status, 0)
  assert.match(run.stdout, /none of the Microsoft SqlClient/)
})

// --require-sqlite: the native SQLite library has to be part of the build (a portable publish keeps it under runtimes/<rid>/native/)
const linuxImage = [
  '/app/Klarix.Api.dll',
  '/app/runtimes/linux-x64/native/libe_sqlite3.so',
  '/app/runtimes/linux-arm64/native/libe_sqlite3.so',
]

test('the Linux requirement needs the library for both architectures', () => {
  assert.deepEqual(findMissingSqlite(linuxImage, 'linux'), [])
  assert.deepEqual(findMissingSqlite(linuxImage.slice(0, 2), 'linux'), ['runtimes/linux-arm64/native/libe_sqlite3.so'])
  assert.equal(findMissingSqlite(['/app/Klarix.Api.dll'], 'linux').length, 2)
})

test('the Windows requirement needs e_sqlite3.dll for win-x64 (next to the program or under runtimes/win-x64/native), with either separator', () => {
  assert.deepEqual(findMissingSqlite([String.raw`publish\backend\runtimes\win-x64\native\e_sqlite3.dll`], 'windows'), [])
  // a self-contained publish for win-x64 puts the library next to the program
  assert.deepEqual(findMissingSqlite([String.raw`artifacts\desktop\publish\e_sqlite3.dll`, 'artifacts/desktop/publish/Klarix.exe'], 'windows'), [])
  assert.deepEqual(findMissingSqlite(['publish/backend/runtimes/win-arm64/native/e_sqlite3.dll'], 'windows'), ['e_sqlite3.dll'])
  assert.deepEqual(findMissingSqlite(['publish/Klarix.exe'], 'windows'), ['e_sqlite3.dll'])
})

test('a library of another operating system does not satisfy the requirement', () => {
  assert.equal(findMissingSqlite(['/app/runtimes/win-x64/native/e_sqlite3.dll', '/app/runtimes/osx-arm64/native/libe_sqlite3.dylib'], 'linux').length, 2)
})

test('the command line with --require-sqlite=linux passes a complete image and names what is missing otherwise', () => {
  const pass = spawnSync(process.execPath, [script, '-', '--require-sqlite=linux'], { input: linuxImage.join('\n') + '\n', encoding: 'utf8' })
  assert.equal(pass.status, 0)
  assert.match(pass.stdout, /native SQLite present \(linux\)/)
  const fail = spawnSync(process.execPath, [script, '-', '--require-sqlite=linux'], { input: linuxImage.slice(0, 2).join('\n') + '\n', encoding: 'utf8' })
  assert.equal(fail.status, 1)
  assert.match(fail.stderr, /linux-arm64\/native\/libe_sqlite3\.so is missing/)
})

test('the switch is optional: without it a list without the library still passes', () => {
  const run = spawnSync(process.execPath, [script, '-'], { input: '/app/Klarix.Api.dll\n', encoding: 'utf8' })
  assert.equal(run.status, 0)
})

test('an unknown option is refused with exit code 2', () => {
  const run = spawnSync(process.execPath, [script, '-', '--require-sqlite=mac'], { input: '/app/Klarix.Api.dll\n', encoding: 'utf8' })
  assert.equal(run.status, 2)
})

test('SqlClient components still fail when the SQLite files are present', () => {
  const run = spawnSync(process.execPath, [script, '-', '--require-sqlite=linux'], { input: [...linuxImage, '/app/Azure.Core.dll'].join('\n') + '\n', encoding: 'utf8' })
  assert.equal(run.status, 1)
})

// ---- debug symbols, environment files, certificates and keys

const strayFiles = [
  '/app/Klarix.Api.pdb', '/app/.env', '/app/.env.production', '/app/klarix_secrets.env', '/app/sign.pfx', '/app/sign.P12', '/app/key.snk', '/app/ca.pem', '/app/tls/server.key',
  String.raw`publish\wwwroot\.env.local`, String.raw`publish\KLARIX.PDB`,
]

test('debug symbols, environment files, certificates and keys are found in every folder, with either separator and in any case', () => {
  assert.deepEqual(findForbiddenFiles(strayFiles).map((f) => f.path), strayFiles)
  // each one alone fails the command line
  for (const file of strayFiles) {
    const run = spawnSync(process.execPath, [script, '-'], { input: `/app/Klarix.Api.dll\n${file}\n`, encoding: 'utf8' })
    assert.equal(run.status, 1, file)
    assert.ok(run.stderr.includes(file), file)
    assert.doesNotMatch(run.stderr, /SQLite only/, 'the hint about SqlClient belongs to the components only')
  }
})

test('names that only look similar are fine', () => {
  const files = ['/app/Microsoft.IdentityModel.Tokens.dll', '/app/environment.js', '/app/keyboard.png', '/app/frontend/assets/key-3f2a.js', '/app/Microsoft.AspNetCore.Cryptography.KeyDerivation.dll', '/app/licenses/monkey.txt', '/app/pem.txt']
  assert.deepEqual(findForbiddenFiles(files), [])
})

/** A zip archive with stored (uncompressed) entries, built by hand: local headers, central directory, end record. */
function zip(entries: Record<string, string>, comment = ''): Buffer {
  const locals: Buffer[] = []
  const central: Buffer[] = []
  let offset = 0
  for (const [name, text] of Object.entries(entries)) {
    const nameBytes = Buffer.from(name)
    const data = Buffer.from(text)
    const local = Buffer.alloc(30)
    local.writeUInt32LE(0x04034b50, 0)
    local.writeUInt32LE(data.length, 18)
    local.writeUInt32LE(data.length, 22)
    local.writeUInt16LE(nameBytes.length, 26)
    const header = Buffer.alloc(46)
    header.writeUInt32LE(0x02014b50, 0)
    header.writeUInt32LE(data.length, 20)
    header.writeUInt32LE(data.length, 24)
    header.writeUInt16LE(nameBytes.length, 28)
    header.writeUInt32LE(offset, 42)
    locals.push(local, nameBytes, data)
    central.push(header, nameBytes)
    offset += 30 + nameBytes.length + data.length
  }
  const directory = Buffer.concat(central)
  const end = Buffer.alloc(22)
  end.writeUInt32LE(0x06054b50, 0)
  end.writeUInt16LE(Object.keys(entries).length, 8)
  end.writeUInt16LE(Object.keys(entries).length, 10)
  end.writeUInt32LE(directory.length, 12)
  end.writeUInt32LE(offset, 16)
  end.writeUInt16LE(Buffer.byteLength(comment), 20)
  return Buffer.concat([...locals, directory, end, Buffer.from(comment)])
}

function withPackage(bytes: Buffer, body: (path: string) => void): void {
  const dir = mkdtempSync(join(tmpdir(), 'klarix-package-check-'))
  try {
    const path = join(dir, 'Klarix-2026.12.20-release-full.nupkg')
    writeFileSync(path, bytes)
    body(path)
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
}

const packageEntries = { 'Klarix.nuspec': '<package/>', 'lib/app/Klarix.exe': 'exe', 'lib/app/e_sqlite3.dll': 'dll', 'lib/app/licenses/': '', 'lib/app/wwwroot/index.html': '<html>' }

test('the files inside an update package are listed without unpacking it, folders left out', () => {
  withPackage(zip(packageEntries, 'a comment'), (path) => {
    assert.deepEqual(listZipEntries(path), ['Klarix.nuspec', 'lib/app/Klarix.exe', 'lib/app/e_sqlite3.dll', 'lib/app/wwwroot/index.html'])
  })
})

test('the command line checks an update package like a folder', () => {
  const run = (path: string) => spawnSync(process.execPath, [script, path, '--require-sqlite=windows'], { encoding: 'utf8' })
  withPackage(zip(packageEntries), (path) => assert.equal(run(path).status, 0, run(path).stderr))
  for (const stray of ['lib/app/Klarix.pdb', 'lib/app/.env', 'lib/app/sign.pfx', 'lib/app/Microsoft.Data.SqlClient.dll']) {
    withPackage(zip({ ...packageEntries, [stray]: 'x' }), (path) => {
      assert.equal(run(path).status, 1, stray)
      assert.ok(run(path).stderr.includes(stray), stray)
    })
  }
})

test('a package that cannot be read completely never passes', () => {
  const good = zip(packageEntries)
  const damaged = Buffer.from(good)
  damaged.writeUInt32LE(0, damaged.indexOf(Buffer.from([0x50, 0x4b, 0x01, 0x02])))
  const zip64 = Buffer.from(good)
  zip64.writeUInt16LE(0xffff, zip64.length - 12)
  const fewer = Buffer.from(good)
  fewer.writeUInt16LE(2, fewer.length - 12)
  for (const [name, bytes] of Object.entries({ text: Buffer.from('not a package'), empty: Buffer.alloc(0), cut: good.subarray(0, good.length - 5), damaged, zip64, fewer })) {
    withPackage(bytes, (path) => {
      assert.throws(() => listZipEntries(path), Error, name)
      assert.equal(spawnSync(process.execPath, [script, path], { encoding: 'utf8' }).status, 2, name)
    })
  }
})

test('a folder is searched to the bottom', () => {
  const dir = mkdtempSync(join(tmpdir(), 'klarix-publish-check-'))
  try {
    mkdirSync(join(dir, 'a', 'b'), { recursive: true })
    writeFileSync(join(dir, 'Klarix.exe'), 'x')
    assert.equal(spawnSync(process.execPath, [script, dir], { encoding: 'utf8' }).status, 0)
    writeFileSync(join(dir, 'a', 'b', '.env'), 'x')
    assert.equal(spawnSync(process.execPath, [script, dir], { encoding: 'utf8' }).status, 1)
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
})
