// One command for the whole suite: "npm test" (or scripts/test-e2e.ps1 from the repository root).
// Builds the frontend and publishes the Release backend, starts a fresh stack (throwaway PostgreSQL, fresh data folder, Playwright server in the
// official Docker image), runs Playwright in two phases (see playwright.config.ts), tears everything down again, and reports the failures the
// backend logged on its own during the run.
// Browser: on a Windows desktop with a second monitor the whole run happens in ONE real browser window on that monitor (visible mode,
// scripts/visible/visible.ts: one worker, tests one after another, with a foreground guard that stops the run when it would take the focus); the specs
// that cannot share that window (tagged @headless, the secure-origin specs) then run in the container as a last phase of the same run. Everywhere
// else, and in CI, everything runs in the headless browser of the Playwright container.
// E2E_HEADLESS=1 forces headless, E2E_VISIBLE=1 insists on visible (and refuses to start where that cannot be done safely), E2E_SLOWMO=<ms> slows the
// visible browser down so steps can be followed, E2E_FOREGROUND_STRICT=1 also fails the run on a change of the foreground that the run did not cause.
// Arguments after "--" go to Playwright and run the main phase (visible mode: then the headless phase for the narrowed specs that need the container) (for example: npm test -- --grep "layout"); E2E_PHASE=instance runs the
// instance phase only. E2E_SKIP_BUILD=1 reuses the last build.
import { spawn, spawnSync } from 'node:child_process'
import { existsSync, readFileSync, rmSync } from 'node:fs'
import { join } from 'node:path'
import { E2E_DIR, RUN_DIR } from './config.ts'
import { BACKEND_LOG, build, down, freePort, startBrowserContainer, up } from './stack.ts'
import * as visible from './visible/visible.ts'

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
let session: visible.Session | null = null
let violation: string | null = null
let visible_ran = false

const say = (message: string) => console.log(`[e2e] ${message}`)

/** The reason written into the stop file (a test that found its window unprotected stops the run this way). */
function readStopReason(): string {
  try {
    return readFileSync(visible.STOP_FILE, 'utf8').trim() || 'the foreground guard asked for a stop'
  } catch {
    return 'the foreground guard asked for a stop'
  }
}

/** Runs one Playwright phase; in visible mode the whole run is ended at once (the process tree) when the foreground guard reports a violation. */
type Phase = 'main' | 'instance' | 'headless'
interface ReportSuite {
  specs?: { file: string }[]
  suites?: ReportSuite[]
}
let containerUp = false

async function runPhase(name: Phase, env: NodeJS.ProcessEnv, extraArgs: string[] = []): Promise<number> {
  // the headless phase of a visible run (and E2E_PHASE=headless) needs the browser container, which the visible run did not start
  if (name === 'headless' && !containerUp) {
    await startBrowserContainer()
    containerUp = true
  }
  const playwright = join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js')
  const child = spawn(process.execPath, [playwright, 'test', ...passThrough, ...extraArgs], { cwd: E2E_DIR, stdio: 'inherit', env: { ...process.env, ...env, E2E_PHASE: name } })
  const watch = session
    ? setInterval(() => {
        if (violation !== null || !existsSync(visible.STOP_FILE)) return
        violation = visible.describeViolation(visible.readGuard()) ?? readStopReason()
        say(`STOP: ${violation}`)
        if (child.pid) spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' })
      }, 200)
    : null
  const status = await new Promise<number>((resolve) => {
    child.on('exit', (code) => resolve(code ?? 1))
    child.on('error', () => resolve(1))
  })
  if (watch) clearInterval(watch)
  return violation ? 3 : status
}

async function main() {
  // reports of earlier runs must not be mistaken for this one
  for (const name of ['main', 'instance', 'headless']) rmSync(join(RUN_DIR, `results-${name}.json`), { force: true })
  const mode = visible.chooseMode()
  say(mode.visible ? `browser: visible (Chromium on ${mode.monitor.device})` : `browser: headless in the Playwright container (${mode.reason})`)
  if (mode.visible && mode.monitor.note) say(`note: ${mode.monitor.note}`)

  // Leftovers of an aborted run first: a running backend locks the files the build is about to replace
  await down({ quiet: true })
  if (process.env.E2E_SKIP_BUILD !== '1') build()
  const state = await up({ browser: mode.visible || process.env.E2E_PHASE === 'headless' ? 'none' : 'container' })
  containerUp = !mode.visible && process.env.E2E_PHASE !== 'headless'

  const phaseEnv: NodeJS.ProcessEnv = {}
  const visible_ = mode.visible
  visible_ran = mode.visible
  // (the headless phase alone needs no visible browser)
  if (mode.visible && process.env.E2E_PHASE !== 'headless') {
    if (!visible.chromiumInstalled()) visible.installChromium(say)
    const layout = visible.planLayout(mode.monitor)
    say(`window: one, at the top-left corner of the monitor, device scale factor ${layout.scale}`)
    session = await visible.start({
      monitor: mode.monitor,
      port: await freePort(),
      layout,
      stackPids: () => [state.pids.backend, state.pids.proxy].filter((pid): pid is number => !!pid),
      log: say,
    })
    Object.assign(phaseEnv, { E2E_VISIBLE: '1', E2E_VISIBLE_WS: session.wsEndpoint })
  }

  if (process.env.E2E_PHASE) {
    // An explicit phase runs that one phase only
    const only: Phase = process.env.E2E_PHASE === 'instance' ? 'instance' : process.env.E2E_PHASE === 'headless' ? 'headless' : 'main'
    exitCode = await runPhase(only, only === 'headless' ? {} : phaseEnv)
  } else if (passThrough.length > 0) {
    // A narrowed run (arguments for Playwright) runs the main phase; in the visible mode the narrowed specs that must run in the container (tagged
    // @headless, the secure-origin ones) follow in the headless phase, so a spec run through the visible mode still runs all of its tests.
    const none = ['--pass-with-no-tests']
    const first = await runPhase('main', phaseEnv, visible_ ? none : [])
    if (visible_ && !violation && headlessCandidates() === 0) {
      exitCode = first
    } else if (visible_ && !violation) {
      // when the main phase ran nothing (only tagged specs were asked for), nobody has created the first administrator yet
      const ranNothing = totalTests('main') === 0
      const second = await runPhase('headless', ranNothing ? { E2E_HEADLESS_SETUP: '1' } : {}, none)
      exitCode = first !== 0 ? first : second
    } else {
      exitCode = first
    }
  } else {
    // The instance phase changes instance-wide settings and runs alone, after the main phase; a red test there does not skip it
    const first = await runPhase('main', phaseEnv)
    const second = violation ? 3 : await runPhase('instance', phaseEnv)
    // Visible mode: what cannot share the one window runs in the container now, with the browser window still open and untouched
    const third = visible_ && !violation ? await runPhase('headless', {}) : 0
    exitCode = first !== 0 ? first : second !== 0 ? second : third
  }

  summarisePhases()
  const unexpected = unexpectedLogEntries()
  if (unexpected.length > 0) {
    console.log(`\n[e2e] The backend logged ${unexpected.length} unexpected failure entr${unexpected.length === 1 ? 'y' : 'ies'} during the run (${join(RUN_DIR, 'backend.log')}):`)
    for (const entry of unexpected.slice(0, 20)) console.log(`        ${entry}`)
  } else {
    console.log('\n[e2e] The backend logged no unexpected failure entries during the run.')
  }
}

/** How many tests the narrowed arguments select in the headless phase (a listing: no browser is started, nothing runs). */
function headlessCandidates(): number {
  const playwright = join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js')
  const listed = spawnSync(process.execPath, [playwright, 'test', '--list', '--reporter=json', '--pass-with-no-tests', ...passThrough], {
    cwd: E2E_DIR,
    encoding: 'utf8',
    maxBuffer: 64 * 1024 * 1024,
    env: { ...process.env, E2E_PHASE: 'headless', E2E_VISIBLE: '', E2E_HEADLESS_SETUP: '' },
  })
  try {
    const walk = (suite: ReportSuite): number => (suite.specs?.length ?? 0) + (suite.suites ?? []).reduce((sum, child) => sum + walk(child), 0)
    return (JSON.parse(listed.stdout) as { suites: ReportSuite[] }).suites.reduce((sum, suite) => sum + walk(suite), 0)
  } catch {
    return 1 // cannot tell: run the phase
  }
}

/** The number of tests a phase ran, from its JSON report (0 when there is none). */
function totalTests(name: Phase): number {
  try {
    const { stats } = JSON.parse(readFileSync(join(RUN_DIR, `results-${name}.json`), 'utf8')) as { stats: { expected: number; unexpected: number; flaky: number; skipped: number } }
    return stats.expected + stats.unexpected + stats.flaky + stats.skipped
  } catch {
    return 0
  }
}

/** What each phase did, from its JSON report, and the specs that ran in the container because they cannot share the one window. */
function summarisePhases() {
  const phases: Phase[] = ['main', 'instance', 'headless']
  for (const name of phases) {
    const file = join(RUN_DIR, `results-${name}.json`)
    if (!existsSync(file) || (name === 'headless' && !visible_ran)) continue
    try {
      const report = JSON.parse(readFileSync(file, 'utf8')) as { stats: { expected: number; unexpected: number; flaky: number; skipped: number; duration: number } }
      const { expected, unexpected, flaky, skipped, duration } = report.stats
      say(`phase ${name}: ${expected} passed, ${unexpected} failed, ${flaky} flaky, ${skipped} skipped, ${Math.round(duration / 1000)} s`)
      if (name === 'headless') {
        // which specs ran in the container instead of the one window, and how many tests each
        const counts = new Map<string, number>()
        const walk = (suite: ReportSuite) => {
          for (const spec of suite.specs ?? []) counts.set(spec.file, (counts.get(spec.file) ?? 0) + 1)
          for (const child of suite.suites ?? []) walk(child)
        }
        for (const suite of (report as unknown as { suites: ReportSuite[] }).suites) walk(suite)
        say(`ran in the container, not in the one window (${[...counts.values()].reduce((a, b) => a + b, 0)} tests): ${[...counts].map(([f, n]) => `${f} ${n}`).join(', ')}`)
      }
    } catch {
      /* no report for this phase */
    }
  }
}

/** Ends the visible browser (windows and server) and the guard, and says what the guard saw. Returns true when the run must count as failed. */
async function finishVisible(): Promise<boolean> {
  if (!session) return false
  const last = await visible.stop(session)
  session = null
  if (!last) return false
  // the first reading is the start of the guard, not a change
  const others = Math.max(0, last.changes - 1 - last.ownChanges)
  say(
    `foreground guard: ${last.ownChanges} foreground changes caused by the run, ${others} by other programs; ${last.protectedFrames} of ${last.frames} browser window(s) confirmed unactivatable without ` +
      `taskbar button, ${last.firstSightOnPrimary} first seen on the primary monitor`,
  )
  say(`browser windows opened during the run: ${last.frames}, confirmed unactivatable without taskbar button: ${last.protectedFrames}`)
  if (violation === null) violation = visible.describeViolation(last)
  if (violation) {
    say(`FAILED: ${violation}`)
    return true
  }
  // a run that ran tests in the visible browser needs exactly one window, and the guard must have confirmed it as unactivatable without taskbar button
  const ranVisible = totalTests('main') + totalTests('instance') > 0
  if (last.frames > 1 || (ranVisible && (last.frames < 1 || last.protectedFrames < 1))) {
    say(`FAILED: the visible run opened ${last.frames} browser windows (it must be exactly one) and ${last.protectedFrames} were confirmed as unactivatable without taskbar button`)
    return true
  }
  if (process.env.E2E_FOREGROUND_STRICT === '1' && others > 0) {
    say(`FAILED (E2E_FOREGROUND_STRICT=1): the foreground window changed ${others} time(s) during the run, though not through the run`)
    return true
  }
  return false
}

process.on('SIGINT', () => {
  void finishVisible()
    .then(() => down())
    .finally(() => process.exit(130))
})

try {
  await main()
} catch (error) {
  console.error(`[e2e] ${error instanceof Error ? error.message : String(error)}`)
  exitCode = 1
} finally {
  if (await finishVisible()) exitCode = 3
  await down()
}
process.exit(exitCode)
