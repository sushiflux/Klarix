// Visible browser mode of the suite: the tests drive ONE real Chromium window on the secondary monitor instead of the headless browser
// (scripts/browser.ts). One window for the whole run: the browser lives in a Playwright server (launchServer, outside the test workers), the workers
// share its single browser context (Playwright's context reuse resets it between tests) and its single page. Rules that make this safe to run
// while somebody works on the same machine:
//   - Nothing opens on the primary monitor: the monitor is resolved BEFORE anything starts (E2E_MONITOR if it names a monitor that
//     exists and is not the primary one, else the largest landscape monitor that is not the primary one); with only one monitor the mode refuses.
//   - Nothing takes the focus: the browser server is started through WMI, so it is not a descendant of the process tree the runner belongs to (only
//     that tree holds the right to take the foreground), every browser window gets WS_EX_NOACTIVATE and no taskbar button and is placed with
//     SWP_NOACTIVATE, and a guard (scripts/visible/desktop.ps1, action agent) watches the foreground window for the whole run, read-only. A change
//     of the foreground to a window of the run itself ends the run (the stop file below) and is reported.
// The mode is for a person at a Windows desktop: CI, Linux and macOS always run headless; E2E_HEADLESS=1 forces headless anywhere.
import { spawn, spawnSync, type ChildProcess } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { E2E_DIR, HOST_MAP_ARG, RUN_DIR } from '../config.ts'

export const VISIBLE_DIR = join(RUN_DIR, 'visible')
const DESKTOP = join(E2E_DIR, 'scripts', 'visible', 'desktop.ps1')
const SERVER = join(E2E_DIR, 'scripts', 'visible', 'server.ts')
const HOSTS = join(E2E_DIR, 'scripts', 'visible', 'hosts.cjs')
const FILES = {
  agentState: join(VISIBLE_DIR, 'guard-state.json'),
  agentLog: join(VISIBLE_DIR, 'guard.log'),
  stop: join(VISIBLE_DIR, 'STOP'),
  roots: join(VISIBLE_DIR, 'roots.txt'),
  serverConfig: join(VISIBLE_DIR, 'server-config.json'),
  serverReady: join(VISIBLE_DIR, 'server-ready.json'),
  serverStop: join(VISIBLE_DIR, 'server-STOP'),
  serverLog: join(VISIBLE_DIR, 'server.log'),
  session: join(VISIBLE_DIR, 'session.json'),
}
// One visible run at a time: a second window would break the rule of one window, and the state folder is shared. The lock lives next to the folder
// (which every start empties).
const LOCK_FILE = join(RUN_DIR, 'visible.lock')
export const GUARD_STATE_FILE = FILES.agentState
export const STOP_FILE = FILES.stop

export interface Monitor {
  device: string
  /** Work area in physical pixels. */
  x: number
  y: number
  width: number
  height: number
  /** Display scale of the monitor (2 = 200 %). */
  scale: number
  note: string | null
}

/** How the one browser window is set up on the monitor. */
export interface Layout {
  /** Always 1 x 1: the window sits at the top-left corner of the monitor (the guard's grid has one cell). */
  cols: number
  rows: number
  /** Chromium --force-device-scale-factor, an INTEGER: physical pixels per CSS pixel. Page emulation stays 1:1 in CSS pixels, so every measurement equals headless. */
  scale: number
  /** Chromium arguments of the browser. */
  args: string[]
}

// Frame around the page that Playwright adds to a window on Windows (see crPage: viewport + 16 x 88 CSS pixels)
const FRAME = { width: 16, height: 88 }

/** The largest viewport any spec uses; the window may grow to this plus the frame. */
export const MAX_VIEWPORT = { width: 1440, height: 900 }

/**
 * The integer scale at which a window of the largest viewport (plus frame) fits the monitor: the display scale of the monitor when it fits, else
 * lower, never below 1. A fractional scale would make Chromium snap CSS lengths to device pixels (a 48 px button measures 47.99 px), so only whole
 * numbers are used.
 */
export function planLayout(monitor: Monitor, viewport: { width: number; height: number } = MAX_VIEWPORT): Layout {
  let scale = 1
  for (let candidate = Math.max(1, Math.floor(monitor.scale)); candidate >= 1; candidate -= 1) {
    if ((viewport.width + FRAME.width) * candidate <= monitor.width && (viewport.height + FRAME.height) * candidate <= monitor.height) {
      scale = candidate
      break
    }
  }
  const args = [
    HOST_MAP_ARG,
    `--force-device-scale-factor=${scale}`,
    // The window is created far outside every monitor, so it cannot be seen anywhere before the guard has put it at the top-left corner of the chosen
    // monitor (the guard does that when the window is created, before it is shown); the size keeps it inside that monitor from the first moment.
    '--window-position=-20000,-20000',
    '--window-size=800,600',
  ]
  return { cols: 1, rows: 1, scale, args }
}

export interface GuardState {
  /** Milliseconds since the epoch of the guard's last write; the guard writes about every 200 ms. */
  heartbeat: number
  hwnd: string
  pid: number
  className: string
  title: string
  /** Changes of the foreground window since the guard started (any program, also the user's own). */
  changes: number
  /** Changes to a window of the run itself: the browser, the backend, the proxy. Anything above 0 stops the run. */
  ownChanges: number
  violation: string | null
  /** Frames whose style was read back as unactivatable and without taskbar button (the audit of the guard). A run that shows a window needs at least 1. */
  protectedFrames: number
  /** Frames that, right now, can be activated or have a taskbar button. Above 0 for more than half a second is a violation. */
  unsafeFrames: number
  /** Browser windows prepared before they were shown (no taskbar button, not activatable, at their tile). */
  preTamed: number
  /** Distinct visible browser windows (frames) the guard saw: the run must have exactly 1. */
  frames: number
  /** Browser windows made unactivatable and without taskbar button after they were shown. */
  tamed: number
  /** Browser windows that were first seen on the primary monitor (must stay 0). */
  firstSightOnPrimary: number
  placements: number
  slots: number
}

export type Mode = { visible: false; reason: string } | { visible: true; monitor: Monitor }

function powershell(args: string[], timeoutMs = 60_000) {
  return spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Sta', '-ExecutionPolicy', 'Bypass', '-File', DESKTOP, ...args], { encoding: 'utf8', windowsHide: true, timeout: timeoutMs })
}

/** Resolves the monitor for the browser windows; throws with the reason when there is none (only the primary monitor). */
export function resolveMonitor(): Monitor {
  const result = powershell(['-Action', 'monitor', '-Named', process.env.E2E_MONITOR ?? ''])
  if (result.status === 3) throw new Error(result.stderr.trim() || 'Only one monitor is connected: the visible browser would open on the primary monitor.')
  if (result.status !== 0) throw new Error(`desktop.ps1 monitor failed (exit ${String(result.status)}): ${result.stderr || result.stdout}`)
  return JSON.parse(result.stdout.trim()) as Monitor
}

/**
 * The folder of the Playwright browsers for the visible mode, the same for the runner (which checks and installs the browser) and for the browser server
 * (which runs outside the runner's process tree): PLAYWRIGHT_BROWSERS_PATH when set, otherwise a folder in the user's home outside AppData. The default
 * folder of Playwright on Windows is below AppData, and a process inside a packaged (MSIX) app sees a different AppData than one outside it: the
 * runner would find the browser it installed there, the server would not.
 */
export function browsersPath(): string {
  return process.env.PLAYWRIGHT_BROWSERS_PATH || join(homedir(), '.cache', 'ms-playwright')
}

interface Lock {
  pid: number
  since: string
  what: string
}

function pidAlive(pid: number): boolean {
  try {
    process.kill(pid, 0)
    return true
  } catch (error) {
    return (error as NodeJS.ErrnoException).code === 'EPERM'
  }
}

function readLock(): Lock | null {
  try {
    return JSON.parse(readFileSync(LOCK_FILE, 'utf8')) as Lock
  } catch {
    return null
  }
}

/** The visible run that is going on right now (not this process), or null. A lock of a process that is gone is stale and ignored. */
function otherRun(): Lock | null {
  const lock = readLock()
  return lock && lock.pid !== process.pid && pidAlive(lock.pid) ? lock : null
}

/**
 * Takes the lock of the visible mode. Another visible run (the suite, or a UI script of the update harness) holding it makes this one wait, up to
 * E2E_VISIBLE_WAIT_S seconds (default 300), then refuse with a message that names it. Nothing of the other run is touched meanwhile.
 */
async function acquireLock(log: (message: string) => void) {
  mkdirSync(RUN_DIR, { recursive: true })
  const deadline = Date.now() + Number(process.env.E2E_VISIBLE_WAIT_S ?? 300) * 1000
  let told = 0
  for (;;) {
    const holder = otherRun()
    if (!holder) {
      rmSync(LOCK_FILE, { force: true })
      try {
        const mine: Lock = { pid: process.pid, since: new Date().toISOString(), what: process.argv.slice(1).join(' ') }
        writeFileSync(LOCK_FILE, JSON.stringify(mine), { flag: 'wx' })
        return
      } catch {
        /* somebody else took it between the check and the write: look again */
      }
    } else if (Date.now() >= deadline) {
      throw new Error(
        `Another visible run is going on (pid ${holder.pid}, since ${holder.since}: ${holder.what}). There is only one visible window, so a second run must not start; ` +
          'wait until it ends (E2E_VISIBLE_WAIT_S sets how long this run waits) or run headless (E2E_HEADLESS=1).',
      )
    } else if (Date.now() - told > 15_000) {
      told = Date.now()
      log(`another visible run is going on (pid ${holder.pid}, since ${holder.since}); waiting for it to end before opening the window`)
    }
    await new Promise((resolve) => setTimeout(resolve, 1000))
  }
}

function releaseLock() {
  if (readLock()?.pid === process.pid) rmSync(LOCK_FILE, { force: true })
}

/**
 * What to run: visible on a Windows desktop with a second monitor, headless otherwise. E2E_HEADLESS=1 and CI force headless; E2E_VISIBLE=1 asks
 * for visible and refuses (throws) when it cannot be done safely instead of falling back.
 */
export function chooseMode(): Mode {
  const explicit = process.env.E2E_VISIBLE === '1'
  if (process.env.E2E_HEADLESS === '1') return { visible: false, reason: 'E2E_HEADLESS=1' }
  if (process.env.CI && !explicit) return { visible: false, reason: 'CI' }
  if (process.platform !== 'win32') {
    if (explicit) throw new Error('The visible browser mode needs Windows (window and focus handling use the Win32 API).')
    return { visible: false, reason: 'not Windows' }
  }
  try {
    const monitor = resolveMonitor()
    // from here on every Playwright call of this process, and the server it starts, uses one folder (see browsersPath)
    process.env.PLAYWRIGHT_BROWSERS_PATH = browsersPath()
    return { visible: true, monitor }
  } catch (error) {
    if (explicit) throw error
    return { visible: false, reason: `no second monitor (${error instanceof Error ? error.message : String(error)})` }
  }
}

export function readGuard(): GuardState | null {
  // the guard replaces the file in one step; a few retries cover the moment of the swap
  for (let attempt = 0; attempt < 5; attempt += 1) {
    try {
      return JSON.parse(readFileSync(FILES.agentState, 'utf8')) as GuardState
    } catch {
      const until = Date.now() + 20
      while (Date.now() < until) { /* short wait, synchronous on purpose: callers are synchronous */ }
    }
  }
  return null
}

/** The Playwright CLI reports the folder of the Chromium it would launch; null when it is not installed. */
export function chromiumInstalled(): boolean {
  const script = "const { chromium } = require('playwright-core'); process.exit(require('fs').existsSync(chromium.executablePath()) ? 0 : 1)"
  const result = spawnSync(process.execPath, ['-e', script], { cwd: E2E_DIR, windowsHide: true, env: process.env })
  return result.status === 0
}

export function installChromium(log: (message: string) => void) {
  log(`downloading the Playwright build of Chromium for Windows into ${browsersPath()} (once; \`playwright install --no-shell chromium\`)`)
  const cli = join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js')
  // A Linux runner (CI) may lack the system libraries of the browser: --with-deps installs them (needs sudo, which CI runners have)
  const withDeps = process.platform === 'linux' && process.env.CI ? ['--with-deps'] : []
  const result = spawnSync(process.execPath, [cli, 'install', ...withDeps, '--no-shell', 'chromium'], { cwd: E2E_DIR, stdio: 'inherit', windowsHide: true, env: process.env })
  if (result.status !== 0) throw new Error('"playwright install chromium" failed; install it by hand and run again.')
}

export interface Session {
  monitor: Monitor
  /** ws:// address of the Playwright server of this session. */
  wsEndpoint: string
  port: number
  guard: ChildProcess
  serverPid: number
  supervisorPid: number
}

interface StartOptions {
  monitor: Monitor
  port: number
  layout: Layout
  /** Pids of the stack (backend, proxy): their windows must never get the foreground either. */
  stackPids: () => number[]
  log: (message: string) => void
}

async function until(what: string, check: () => boolean, timeoutMs: number) {
  const deadline = Date.now() + timeoutMs
  while (Date.now() < deadline) {
    if (check()) return
    await new Promise((resolve) => setTimeout(resolve, 100))
  }
  throw new Error(`Timeout waiting for ${what}`)
}

function writeRoots(browser: number[], stack: number[]) {
  writeFileSync(FILES.roots, `browser ${browser.join(' ')}\nstack ${stack.join(' ')}\n`)
}

/** What a browser host gives the runner: where the tests connect, and the processes to supervise and to end. */
export interface BrowserHost {
  /** The Playwright websocket the test workers connect to (they share the one browser behind it). */
  wsEndpoint: string
  /** The process that owns the browser (ends the browser with it); its descendants are the "browser tree" the guard watches. */
  supervisorPid: number
  browserPid: number
}

/**
 * THE place where the browser is started: one window, outside the runner's process tree (through WMI), serving a Playwright endpoint. Everything else
 * (guard, layout, tests) only needs the returned endpoint and the pids. Another host of the one window, for example a Windows program with an embedded
 * WebView2 that is started with a remote debugging port, replaces this function and keeps the contract: a Playwright endpoint whose browser has ONE
 * context with ONE page that Playwright's context reuse can reset between tests.
 */
async function startBrowserHost(options: StartOptions): Promise<BrowserHost> {
  // WMI starts the small supervisor (server.ts), which launches the one Chromium (Playwright launchServer) and serves it; the browser is a child of the
  // supervisor, which is a child of the WMI host. hosts.cjs lets the server resolve host.docker.internal for route.fetch / page.request.
  writeFileSync(FILES.serverConfig, JSON.stringify({
    port: options.port, path: 'klarix', browsersPath: process.env.PLAYWRIGHT_BROWSERS_PATH, args: options.layout.args, runnerPid: process.pid,
    stopFile: FILES.serverStop, logFile: FILES.serverLog, readyFile: FILES.serverReady,
  }))
  const started = powershell(['-Action', 'start', '-CommandLine', `"${process.execPath}" --require "${HOSTS}" "${SERVER}" "${FILES.serverConfig}"`, '-Directory', E2E_DIR])
  if (started.status !== 0) throw new Error(`Could not start the browser server through WMI: ${started.stderr || started.stdout}`)
  const supervisorPid = Number(started.stdout.trim())
  const serverLog = () => (existsSync(FILES.serverLog) ? readFileSync(FILES.serverLog, 'utf8').trim() : '(the server wrote no log)')
  const folder = process.env.PLAYWRIGHT_BROWSERS_PATH ?? '(default)'
  // Ready, or a reason: the server writes { error } when it cannot start the browser, and the process may simply be gone (it has no console to report to)
  const deadline = Date.now() + 60_000
  while (!existsSync(FILES.serverReady)) {
    if (!pidAlive(supervisorPid)) {
      killTree(supervisorPid)
      throw new Error(`The browser server ended before it was ready (browsers folder ${folder}). Its log:\n${serverLog()}`)
    }
    if (Date.now() > deadline) {
      killTree(supervisorPid)
      throw new Error(`Timeout waiting for the browser server (WMI, 60 s; browsers folder ${folder}). Its log:\n${serverLog()}`)
    }
    await new Promise((resolve) => setTimeout(resolve, 100))
  }
  const answer = JSON.parse(readFileSync(FILES.serverReady, 'utf8')) as { error?: string }
  if (answer.error) {
    killTree(supervisorPid)
    throw new Error(`The browser could not be started: ${answer.error}`)
  }
  const ready = JSON.parse(readFileSync(FILES.serverReady, 'utf8')) as { pid: number; serverPid: number }
  return { wsEndpoint: `ws://127.0.0.1:${options.port}/klarix`, supervisorPid: ready.pid, browserPid: ready.serverPid }
}

/** Starts the guard, then the browser server (through WMI, outside the runner's process tree), and returns when both are ready. */
export async function start(options: StartOptions): Promise<Session> {
  await acquireLock(options.log)
  stopLeftovers()
  rmSync(VISIBLE_DIR, { recursive: true, force: true })
  mkdirSync(VISIBLE_DIR, { recursive: true })
  writeRoots([], options.stackPids())

  // The guard first: it reads the foreground window before anything of the run exists, and it is the one that makes browser windows safe.
  // It is a child of the runner on purpose (no window, nothing to activate); it ends with the stop file or when the time is up.
  const guard = spawn('powershell.exe', [
    '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', DESKTOP, '-Action', 'agent',
    '-StateFile', FILES.agentState, '-LogFile', FILES.agentLog, '-StopFile', FILES.stop, '-RootsFile', FILES.roots,
    '-Named', options.monitor.device, '-Cols', String(options.layout.cols), '-Rows', String(options.layout.rows),
    '-Seconds', '14400', '-RunnerPid', String(process.pid),
  ], { windowsHide: true, stdio: 'ignore' })
  try {
    await until('the foreground guard', () => (readGuard()?.heartbeat ?? 0) > 0, 30_000)
  } catch (error) {
    killTree(guard.pid)
    releaseLock()
    throw error
  }
  options.log(`foreground guard running; browser windows go to ${options.monitor.device} (${options.monitor.width}x${options.monitor.height} at ${options.monitor.x},${options.monitor.y})`)

  let host: BrowserHost | null = null
  try {
    host = await startBrowserHost(options)
    // The browser tree is everything below the supervisor; the guard re-reads this file when it changes
    writeRoots([host.supervisorPid], options.stackPids())
    writeFileSync(FILES.session, JSON.stringify({ guard: guard.pid, supervisor: host.supervisorPid, server: host.browserPid }))
    options.log(`browser server on 127.0.0.1:${options.port} (started through WMI, supervisor pid ${host.supervisorPid})`)
  } catch (error) {
    // never leave the guard or a half-started server behind
    killTree(guard.pid)
    writeFileSync(FILES.serverStop, 'stop')
    killTree(host?.supervisorPid)
    killTree(host?.browserPid)
    releaseLock()
    throw error
  }
  return { monitor: options.monitor, wsEndpoint: host.wsEndpoint, port: options.port, guard, serverPid: host.browserPid, supervisorPid: host.supervisorPid }
}

function killTree(pid: number | undefined) {
  if (!pid) return
  spawnSync('taskkill', ['/PID', String(pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' })
}

/** Ends what a crashed earlier run left behind (guard, supervisor, browsers). */
export function stopLeftovers() {
  // a visible run that is alive owns the folder: never touch its browser or guard
  if (otherRun()) return
  try {
    const session = JSON.parse(readFileSync(FILES.session, 'utf8')) as { guard?: number; supervisor?: number; server?: number }
    killTree(session.supervisor)
    killTree(session.server)
    killTree(session.guard)
  } catch {
    /* nothing left */
  }
  rmSync(FILES.session, { force: true })
}

/** Stops the browser server (and with it every window), then the guard. Returns the guard's last state. */
export async function stop(session: Session | null): Promise<GuardState | null> {
  if (session) {
    writeFileSync(FILES.serverStop, 'stop')
    // the supervisor ends the server and its browsers; wait for it, then make sure
    await until('the browser server to end', () => !pidAlive(session.supervisorPid), 15_000).catch(() => {})
    killTree(session.supervisorPid)
    killTree(session.serverPid)
  }
  // let the guard read the foreground one last time after the windows are gone
  await new Promise((resolve) => setTimeout(resolve, 600))
  const last = readGuard()
  writeFileSync(FILES.stop, 'run finished')
  if (session) {
    await until('the guard to end', () => session.guard.exitCode !== null, 10_000).catch(() => killTree(session.guard.pid))
  }
  rmSync(FILES.session, { force: true })
  releaseLock()
  return last
}

/**
 * Why a visible run must not go on, read from the guard: a window that can take the focus, a guard that stopped reporting. With 'window expected' also
 * a window that the guard never confirmed as safe (it may be showing without its protection, or the guard does not see it).
 */
export function unsafeReason(state: GuardState | null, windowExpected: boolean, maxAgeMs = 5_000): string | null {
  if (!state) return 'the foreground guard reports nothing; the foreground is not being watched'
  if (Date.now() - state.heartbeat > maxAgeMs) return 'the foreground guard has stopped reporting'
  const violation = describeViolation(state)
  if (violation) return violation
  if (state.unsafeFrames > 0) return `${state.unsafeFrames} browser window(s) can be activated or have a taskbar button`
  if (windowExpected && state.protectedFrames < 1) return 'the browser window is open but the guard has not confirmed it as unactivatable without taskbar button (frames seen: ' + state.frames + ')'
  return null
}

/**
 * Waits (up to timeoutMs) until the guard has confirmed a window as safe; ends the run through the stop file and throws when it does not. Called where a
 * test or script has just opened its page: no step of a test may run in a window whose protection is not proven.
 */
export async function requireProtectedWindow(timeoutMs = 5_000): Promise<void> {
  const deadline = Date.now() + timeoutMs
  for (;;) {
    const state = readGuard()
    if (state && state.protectedFrames >= 1 && state.unsafeFrames === 0 && !state.violation) return
    const reason = unsafeReason(state, false)
    if (reason || Date.now() > deadline) {
      const why = reason ?? `the guard did not confirm the browser window as unactivatable without taskbar button within ${timeoutMs / 1000} s (frames seen: ${state?.frames ?? 'n/a'})`
      try {
        writeFileSync(FILES.stop, why)
      } catch {
        /* the folder is gone: the run is over anyway */
      }
      throw new Error(`Visible run stopped before the first step: ${why}`)
    }
    await new Promise((resolve) => setTimeout(resolve, 50))
  }
}

/** The sentence for a stopped run. */
export function describeViolation(state: GuardState | null): string | null {
  if (!state) return null
  if (state.violation) return `${state.violation}. The run was stopped.`
  return null
}
