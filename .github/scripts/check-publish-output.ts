// Fails when a shipped build contains the proprietary Microsoft SqlClient / Azure client components. Klarix supports PostgreSQL only
// (SQL Server was removed completely, 2026-11-27); the proprietary components came in with the SQL Server provider and their licence does
// not allow redistribution in this form (decision 2026-11-26), so this stays as a guard against one slipping back in through a dependency.
// Used on the Release publish output in CI, in the installer job and on the file list of the production Docker image.
//
//   node .github/scripts/check-publish-output.ts <publish folder>      scans the folder recursively
//   find /app -type f | node .github/scripts/check-publish-output.ts - reads one path per line from stdin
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
  const [source] = argv
  if (!source) {
    console.error('usage: check-publish-output.ts <publish folder> | -')
    return 2
  }
  const paths = source === '-' ? readFileSync(0, 'utf-8').split(/\r?\n/).filter(Boolean) : listFiles(source)
  if (paths.length === 0) {
    console.error('::error::No files to check, the publish output is empty or the path is wrong.')
    return 2
  }
  const found = findForbidden(paths)
  if (found.length > 0) {
    for (const f of found) console.error(`::error::${f.path}: ${f.what} must not be part of a shipped build.`)
    console.error('::error::Klarix supports PostgreSQL only. Find the package that pulls these components in (dotnet nuget why <package>) and remove it.')
    return 1
  }
  console.log(`OK: ${paths.length} files checked, none of the Microsoft SqlClient / Azure client components found.`)
  return 0
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
