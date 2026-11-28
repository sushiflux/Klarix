// Run with: node --test .github/scripts/
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { findForbidden } from './check-publish-output.ts'

test('a clean publish list passes', () => {
  const files = ['Klarix.Api.dll', 'Npgsql.dll', 'Microsoft.EntityFrameworkCore.dll', 'Microsoft.IdentityModel.Tokens.dll', 'runtimes/linux-x64/native/libsodium.so']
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
  assert.match(run.stderr, /PostgreSQL only/)
})

test('the command line passes a clean list', () => {
  const run = spawnSync(process.execPath, [script, '-'], { input: '/app/Klarix.Api.dll\n/app/Npgsql.dll\n', encoding: 'utf8' })
  assert.equal(run.status, 0)
  assert.match(run.stdout, /none of the Microsoft SqlClient/)
})
