// Fails when a shipped build contains the proprietary Microsoft SqlClient / Azure client components, and, with --require-sqlite, when
// the native SQLite library is missing. SQL Server was removed completely (2026-11-27); the proprietary components came in with the SQL
// Server provider and their licence does not allow redistribution in this form (decision 2026-11-26), so this stays as a guard against
// one slipping back in through a dependency. The database is SQLite (decision 2026-12-03): a build without its native library would
// start and then fail on the first database access, so the files are required where the build runs.
// It also fails on files that never belong into a shipped build: debug symbols (.pdb), environment files with settings or secrets (.env) and
// certificates or private keys (.pfx, .p12, .snk, .pem, .key).
// Used on the Release publish output in CI, in the Windows program build (deploy/windows_desktop/build.ps1: the publish folder and the finished
// update package), before the GitHub release (the update package once more) and on the file list of the production Docker images.
//
//   node .github/scripts/check-publish-output.ts <publish folder>      scans the folder recursively
//   node .github/scripts/check-publish-output.ts <package>.nupkg       lists the files inside the package (a zip archive), unpacks nothing
//   find /app -type f | node .github/scripts/check-publish-output.ts - reads one path per line from stdin
//
// Optional switch, after the source:
//   --require-sqlite=linux    runtimes/linux-x64/native/libe_sqlite3.so and runtimes/linux-arm64/native/libe_sqlite3.so (the Docker image,
//                             published for both architectures)
//   --require-sqlite=windows  e_sqlite3.dll: next to the program in a publish for win-x64 (the Windows program, self-contained), or under
//                             runtimes/win-x64/native/ in a portable publish; a library of another processor architecture does not count
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { closeSync, fstatSync, openSync, readdirSync, readFileSync, readSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'

/** Proprietary components (matched against the base name, case-insensitive) that must never be in a shipped build. */
export const FORBIDDEN_COMPONENTS: Array<{ pattern: RegExp; what: string }> = [
  { pattern: /^microsoft\.data\.sqlclient/i, what: 'Microsoft.Data.SqlClient (proprietary)' },
  { pattern: /^microsoft\.identity\.client/i, what: 'Microsoft.Identity.Client (proprietary)' },
  { pattern: /^microsoft\.entityframeworkcore\.sqlserver/i, what: 'Microsoft.EntityFrameworkCore.SqlServer provider' },
  { pattern: /^microsoft\.sqlserver\./i, what: 'Microsoft.SqlServer.* components' },
  { pattern: /^azure\.(identity|core)/i, what: 'Azure.* components pulled in by the Microsoft SqlClient' },
  { pattern: /^microsoft\.data\.sqlclient\.sni/i, what: 'Microsoft.Data.SqlClient.SNI native files (proprietary)' },
]

/** Files (matched against the base name, case-insensitive) that never belong into a shipped build, whatever program they come from. */
export const FORBIDDEN_FILES: Array<{ pattern: RegExp; what: string }> = [
  { pattern: /\.pdb$/i, what: 'debug symbols (.pdb)' },
  { pattern: /^\.env|\.env$/i, what: 'an environment file (.env, may hold secrets)' },
  { pattern: /\.(?:pfx|p12|snk|pem|key)$/i, what: 'a certificate or private key' },
]

function match(paths: string[], patterns: Array<{ pattern: RegExp; what: string }>): Array<{ path: string; what: string }> {
  const found: Array<{ path: string; what: string }> = []
  for (const path of paths) {
    const base = path.split('\\').join('/').split('/').pop() ?? path
    const hit = patterns.find((f) => f.pattern.test(base))
    if (hit) found.push({ path, what: hit.what })
  }
  return found
}

/** Returns the paths of proprietary components with the reason; empty when the list is clean. */
export function findForbidden(paths: string[]): Array<{ path: string; what: string }> {
  return match(paths, FORBIDDEN_COMPONENTS)
}

/** Returns the paths of debug symbols, environment files, certificates and keys with the reason; empty when the list is clean. */
export function findForbiddenFiles(paths: string[]): Array<{ path: string; what: string }> {
  return match(paths, FORBIDDEN_FILES)
}

/**
 * The file names inside a zip archive (a .nupkg is one), read from its central directory; nothing is unpacked. An archive that needs zip64
 * (over 4 GB or 65534 entries) or is damaged throws: a list that may be incomplete must not pass a check.
 */
export function listZipEntries(path: string): string[] {
  const fd = openSync(path, 'r')
  try {
    const size = fstatSync(fd).size
    const read = (position: number, length: number): Buffer => {
      const buffer = Buffer.alloc(length)
      let done = 0
      while (done < length) {
        const n = readSync(fd, buffer, done, length - done, position + done)
        if (n === 0) throw new Error(`${path} ends too early: not a complete zip archive`)
        done += n
      }
      return buffer
    }
    // The end record is the last 22 bytes, followed by a comment of at most 65535 bytes
    const tailLength = Math.min(size, 22 + 0xffff)
    const tail = read(size - tailLength, tailLength)
    let end = -1
    for (let i = tail.length - 22; i >= 0 && end < 0; i--) {
      if (tail.readUInt32LE(i) === 0x06054b50 && i + 22 + tail.readUInt16LE(i + 20) === tail.length) end = i
    }
    if (end < 0) throw new Error(`${path} is not a zip archive`)
    const count = tail.readUInt16LE(end + 10)
    const directorySize = tail.readUInt32LE(end + 12)
    const directoryStart = tail.readUInt32LE(end + 16)
    if (count === 0xffff || directorySize === 0xffffffff || directoryStart === 0xffffffff) throw new Error(`${path} is a zip64 archive, which this check cannot read`)
    if (directoryStart + directorySize > size) throw new Error(`${path} has a damaged directory`)
    const directory = read(directoryStart, directorySize)
    const names: string[] = []
    let at = 0
    for (let i = 0; i < count; i++) {
      if (at + 46 > directory.length || directory.readUInt32LE(at) !== 0x02014b50) throw new Error(`${path} has a damaged directory`)
      const nameLength = directory.readUInt16LE(at + 28)
      const next = at + 46 + nameLength + directory.readUInt16LE(at + 30) + directory.readUInt16LE(at + 32)
      if (next > directory.length) throw new Error(`${path} has a damaged directory`)
      names.push(directory.toString('utf8', at + 46, at + 46 + nameLength))
      at = next
    }
    if (at !== directory.length) throw new Error(`${path} has a damaged directory`)
    return names.filter((name) => !name.endsWith('/'))
  } finally {
    closeSync(fd)
  }
}

/** The native SQLite files a build must contain, by target. A portable publish keeps them under runtimes/<rid>/native/. */
export const REQUIRED_SQLITE: Record<string, string[]> = {
  linux: ['runtimes/linux-x64/native/libe_sqlite3.so', 'runtimes/linux-arm64/native/libe_sqlite3.so'],
  windows: ['e_sqlite3.dll'],
}

/**
 * Returns the required native SQLite files that are not in the list (compared case-insensitive, either separator). For Windows the
 * library counts at the root of a publish for win-x64 (self-contained) and under runtimes/win-x64/native/ (portable publish); one under
 * another runtimes/<rid>/ folder (a different processor) does not.
 */
export function findMissingSqlite(paths: string[], target: string): string[] {
  const normalized = paths.map((p) => p.split('\\').join('/').toLowerCase())
  const found = (p: string, need: string): boolean => {
    if (p !== need && !p.endsWith('/' + need)) return false
    if (target !== 'windows') return true
    return !p.includes('/runtimes/') || p.endsWith('/runtimes/win-x64/native/' + need)
  }
  return (REQUIRED_SQLITE[target] ?? []).filter((need) => !normalized.some((p) => found(p, need)))
}

function listFiles(dir: string): string[] {
  const out: string[] = []
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name)
    if (entry.isDirectory()) out.push(...listFiles(full))
    else out.push(full)
  }
  return out
}

function main(argv: string[]): number {
  const [source, ...options] = argv
  if (!source) {
    console.error('usage: check-publish-output.ts <publish folder> | <package>.nupkg | - [--require-sqlite=linux|windows]')
    return 2
  }
  let sqliteTarget: string | undefined
  for (const option of options) {
    const match = /^--require-sqlite=(linux|windows)$/.exec(option)
    if (!match) {
      console.error(`::error::Unknown option ${option}. Allowed: --require-sqlite=linux or --require-sqlite=windows.`)
      return 2
    }
    sqliteTarget = match[1]
  }
  let paths: string[]
  try {
    if (source === '-') paths = readFileSync(0, 'utf-8').split(/\r?\n/).filter(Boolean)
    else paths = /\.nupkg$/i.test(source) ? listZipEntries(source) : listFiles(source)
  } catch (e) {
    console.error(`::error::${(e as Error).message}`)
    return 2
  }
  if (paths.length === 0) {
    console.error('::error::No files to check, the publish output is empty or the path is wrong.')
    return 2
  }
  const found = findForbidden(paths)
  const files = findForbiddenFiles(paths)
  for (const f of [...found, ...files]) console.error(`::error::${f.path}: ${f.what} must not be part of a shipped build.`)
  if (found.length > 0) {
    console.error('::error::Klarix uses SQLite only. Find the package that pulls these components in (dotnet nuget why <package>) and remove it.')
  }
  if (files.length > 0) {
    console.error('::error::Debug symbols, environment files, certificates and keys stay out of every image and package. Release builds publish with -p:DebugType=none; find out where another file comes from and leave it out of the publish.')
  }
  if (found.length > 0 || files.length > 0) return 1
  if (sqliteTarget) {
    const missing = findMissingSqlite(paths, sqliteTarget)
    if (missing.length > 0) {
      for (const need of missing) console.error(`::error::${need} is missing: the build would fail on its first database access.`)
      console.error('::error::The native SQLite library comes with the SQLitePCLRaw bundle of Microsoft.EntityFrameworkCore.Sqlite; check that a publish for this target keeps the runtimes folder.')
      return 1
    }
  }
  console.log(`OK: ${paths.length} files checked, none of the Microsoft SqlClient / Azure client components found, no debug symbols, environment or key files${sqliteTarget ? `, native SQLite present (${sqliteTarget})` : ''}.`)
  return 0
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
