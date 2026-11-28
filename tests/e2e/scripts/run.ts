// One command for the whole suite: "npm test" (or scripts/test-e2e.ps1 from the repository root).
// Builds the frontend and publishes the Release backend, starts a fresh stack (throwaway PostgreSQL, fresh data folder, Playwright server in the
// official Docker image), runs Playwright in two phases (see playwright.config.ts), tears everything down again, and reports the failures the
// backend logged on its own during the run.
// Arguments after "--" go to Playwright and run the main phase only (for example: npm test -- --grep "layout"); E2E_PHASE=instance runs the
// instance phase only. E2E_SKIP_BUILD=1 reuses the last build.
import { spawnSync } from 'node:child_process'
import { existsSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { E2E_DIR, RUN_DIR } from './config.ts'
import { BACKEND_LOG, build, down, up } from './stack.ts'

const passThrough = process.argv.slice(2)

// What the suite provokes on purpose and the backend therefore logs as a failure: the first connection probe of a database that does not
// exist yet, the answers of maintenance mode (503) and the bank fetch against a closed port that the account test runs.
const EXPECTED: ((category: string, text: string) => boolean)[] = [
  (category) => category === 'EFCore.Database.Connection',
  (_category, text) => text.includes(': 503 maintenance bei '),
  (category, text) => category === 'Klarix.Api.Services.BankSyncService' && text.includes('127.0.0.1:1'),
]

/** "fail" and "crit" entries of the backend log that the suite did not provoke itself (category and first message line). */
function unexpectedLogEntries(): string[] {
  if (!existsSync(BACKEND_LOG)) return []
  const lines = readFileSync(BACKEND_LOG, 'utf8').split(/\r?\n/)
  const out: string[] = []
  lines.forEach((line, index) => {
    const header = /^\d\d:\d\d:\d\d\s+(fail|crit):\s+(\S+)/.exec(line)
    if (!header) return
    // the entry continues on the indented lines below its header
    const body: string[] = []
    for (let next = index + 1; next < lines.length && /^\s/.test(lines[next]); next += 1) body.push(lines[next])
    const text = body.join('\n')
    if (EXPECTED.some((matches) => matches(header[2], text))) return
    out.push(`${header[1]} ${header[2]}: ${(body[0] ?? '').trim()}`)
  })
  return out
}

let exitCode = 1

async function main() {
  // Leftovers of an aborted run first: a running backend locks the files the build is about to replace
  await down({ quiet: true })
  if (process.env.E2E_SKIP_BUILD !== '1') build()
  await up()

  const playwright = join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js')
  const runPhase = (name: 'main' | 'instance') =>
    spawnSync(process.execPath, [playwright, 'test', ...passThrough], { cwd: E2E_DIR, stdio: 'inherit', env: { ...process.env, E2E_PHASE: name } }).status ?? 1
  if (passThrough.length > 0 || process.env.E2E_PHASE) {
    // A narrowed run (arguments for Playwright, or an explicit phase) runs that one phase only
    exitCode = runPhase(process.env.E2E_PHASE === 'instance' ? 'instance' : 'main')
  } else {
    // The instance phase changes instance-wide settings and runs alone, after the main phase; a red test there does not skip it
    const first = runPhase('main')
    const second = runPhase('instance')
    exitCode = first !== 0 ? first : second
  }

  const unexpected = unexpectedLogEntries()
  if (unexpected.length > 0) {
    console.log(`\n[e2e] The backend logged ${unexpected.length} unexpected failure entr${unexpected.length === 1 ? 'y' : 'ies'} during the run (${join(RUN_DIR, 'backend.log')}):`)
    for (const entry of unexpected.slice(0, 20)) console.log(`        ${entry}`)
  } else {
    console.log('\n[e2e] The backend logged no unexpected failure entries during the run.')
  }
}

process.on('SIGINT', () => {
  void down().finally(() => process.exit(130))
})

try {
  await main()
} catch (error) {
  console.error(`[e2e] ${error instanceof Error ? error.message : String(error)}`)
  exitCode = 1
} finally {
  await down()
}
process.exit(exitCode)
