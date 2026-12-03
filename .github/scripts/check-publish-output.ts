// Fails when a shipped build contains the proprietary Microsoft SqlClient / Azure client components, and, with --require-sqlite, when
// the native SQLite library is missing. SQL Server was removed completely (2026-11-27); the proprietary components came in with the SQL
// Server provider and their licence does not allow redistribution in this form (decision 2026-11-26), so this stays as a guard against
// one slipping back in through a dependency. The database is SQLite (decision 2026-12-03): a build without its native library would
// start and then fail on the first database access, so the files are required where the build runs.
// Used on the Release publish output in CI, in the Windows program build (deploy/windows_desktop/build.ps1) and on the file list of the production Docker image.
//
//   node .github/scripts/check-publish-output.ts <publish folder>      scans the folder recursively
//   find /app -type f | node .github/scripts/check-publish-output.ts - reads one path per line from stdin
//
// Optional switch, after the source:
//   --require-sqlite=linux    runtimes/linux-x64/native/libe_sqlite3.so and runtimes/linux-arm64/native/libe_sqlite3.so (the Docker image,
//                             published for both architectures)
//   --require-sqlite=windows  e_sqlite3.dll: next to the program in a publish for win-x64 (the Windows program, self-contained), or under
//                             runtimes/win-x64/native/ in a portable publish; a library of another processor architecture does not count
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'

/** File-name patterns (matched against the base name, case-insensitive) that must never be in a shipped build. */
export const FORBIDDEN: Array<{ pattern: RegExp; what: string }> = [
  { pattern: /^microsoft\.data\.sqlclient/i, what: 'Microsoft.Data.SqlClient (proprietary)' },
  { pattern: /^microsoft\.identity\.client/i, what: 'Microsoft.Identity.Client (proprietary)' },
  { pattern: /^microsoft\.entityframeworkcore\.sqlserver/i, what: 'Microsoft.EntityFrameworkCore.SqlServer provider' },
  { pattern: /^microsoft\.sqlserver\./i, what: 'Microsoft.SqlServer.* components' },
  { pattern: /^azure\.(identity|core)/i, what: 'Azure.* components pulled in by the Microsoft SqlClient' },
  { pattern: /^microsoft\.data\.sqlclient\.sni/i, what: 'Microsoft.Data.SqlClient.SNI native files (proprietary)' },
]

/** Returns the offending paths with the reason; empty when the list is clean. */
export function findForbidden(paths: string[]): Array<{ path: string; what: string }> {
  const found: Array<{ path: string; what: string }> = []
  for (const path of paths) {
    const base = path.split('\\').join('/').split('/').pop() ?? path
    const hit = FORBIDDEN.find((f) => f.pattern.test(base))
    if (hit) found.push({ path, what: hit.what })
  }
  return found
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
    console.error('usage: check-publish-output.ts <publish folder> | - [--require-sqlite=linux|windows]')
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
  const paths = source === '-' ? readFileSync(0, 'utf-8').split(/\r?\n/).filter(Boolean) : listFiles(source)
  if (paths.length === 0) {
    console.error('::error::No files to check, the publish output is empty or the path is wrong.')
    return 2
  }
  const found = findForbidden(paths)
  if (found.length > 0) {
    for (const f of found) console.error(`::error::${f.path}: ${f.what} must not be part of a shipped build.`)
    console.error('::error::Klarix uses SQLite only. Find the package that pulls these components in (dotnet nuget why <package>) and remove it.')
    return 1
  }
  if (sqliteTarget) {
    const missing = findMissingSqlite(paths, sqliteTarget)
    if (missing.length > 0) {
      for (const need of missing) console.error(`::error::${need} is missing: the build would fail on its first database access.`)
      console.error('::error::The native SQLite library comes with the SQLitePCLRaw bundle of Microsoft.EntityFrameworkCore.Sqlite; check that a publish for this target keeps the runtimes folder.')
      return 1
    }
  }
  console.log(`OK: ${paths.length} files checked, none of the Microsoft SqlClient / Azure client components found${sqliteTarget ? `, native SQLite present (${sqliteTarget})` : ''}.`)
  return 0
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
