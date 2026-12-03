// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { findForbidden, findMissingSqlite } from './check-publish-output.ts'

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
