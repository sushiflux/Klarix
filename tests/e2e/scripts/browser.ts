// The headless browser of the suite: Playwright's own Chromium (the headless shell) on this machine, served by "playwright run-server" on 127.0.0.1 and
// reached by the test workers over a websocket. Every worker gets a browser of its own (run-server starts one per connection), so the workers do not
// share a clipboard or a crash, and the clipboard is the headless shell's, in memory: the specs that press a copy button never touch the clipboard
// of the person at the machine. No container and no extra service; it runs on Windows, macOS and Linux (CI) and opens no window anywhere.
// What the browser needs to reach the app (the host name mapping) comes from the client: playwright.config.ts passes it as launch options.
import { spawn, spawnSync } from 'node:child_process'
import { closeSync, existsSync, mkdirSync, openSync, readFileSync, rmSync } from 'node:fs'
import { join } from 'node:path'
import { E2E_DIR, PORTS, RUN_DIR } from './config.ts'
import { browsersPath } from './visible/visible.ts'

const DIR = join(RUN_DIR, 'headless')
const LOG = join(DIR, 'server.log')

/** Ends a process and everything below it. */
export function killTree(pid: number | undefined) {
  if (!pid) return
  try {
    if (process.platform === 'win32') spawnSync('taskkill', ['/PID', String(pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' })
    else {
      // the processes of the stack are started detached, so each leads its own group: the signal reaches the browsers below the server too
      try {
        process.kill(-pid, 'SIGKILL')
      } catch {
        process.kill(pid, 'SIGKILL')
      }
    }
  } catch {
    /* already gone */
  }
}

/** Puts the headless shell in the browsers folder when it is not there yet (when it is, this only reads the local registry and downloads nothing). */
function installHeadlessShell(log: (message: string) => void) {
  const cli = join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js')
  // A Linux runner (CI) may lack the system libraries of the browser: --with-deps installs them (needs sudo, which CI runners have)
  const withDeps = process.platform === 'linux' && process.env.CI ? ['--with-deps'] : []
  const result = spawnSync(process.execPath, [cli, 'install', ...withDeps, '--only-shell', 'chromium'], { cwd: E2E_DIR, encoding: 'utf8', windowsHide: true, env: process.env })
  if (result.status !== 0) throw new Error(`"playwright install --only-shell chromium" failed; install it by hand and run again.\n${result.stdout}${result.stderr}`)
  if (/downloading/i.test(result.stdout + result.stderr)) log('downloaded the headless shell of Playwright (once)')
}

/**
 * Starts the Playwright server of the headless browser on 127.0.0.1:5328 and returns its process id (the caller keeps it in the run state and ends it
 * with killTree). Installs the headless shell first when it is missing (once). Throws with the log of the server when it does not come up.
 */
export async function startHeadlessBrowser(log: (message: string) => void): Promise<number> {
  // One folder for the runner and the server (the default of Playwright on Windows lies below AppData, which not every process can start programs from)
  process.env.PLAYWRIGHT_BROWSERS_PATH = browsersPath()
  installHeadlessShell(log)

  rmSync(DIR, { recursive: true, force: true })
  mkdirSync(DIR, { recursive: true })
  log(`starting the headless browser server on 127.0.0.1:${PORTS.playwright}`)
  const out = openSync(LOG, 'w')
  // Windows: through hidden-console.ts, otherwise a terminal window opens for every browser the server starts
  const hidden = process.platform === 'win32' ? [join(E2E_DIR, 'scripts', 'hidden-console.ts')] : []
  const child = spawn(
    process.execPath,
    // --unsafe: the server accepts the browser arguments of the client (the host name mapping); it listens on loopback only and serves our own test runner
    // hosts.cjs: the requests the server makes for the tests (route.fetch, page.request) resolve host.docker.internal like the browser does
    [...hidden, '--require', join(E2E_DIR, 'scripts', 'visible', 'hosts.cjs'), join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js'), 'run-server', '--host', '127.0.0.1', '--port', String(PORTS.playwright), '--path', '/klarix', '--unsafe'],
    { cwd: E2E_DIR, detached: true, windowsHide: true, stdio: ['ignore', out, out], env: process.env },
  )
  child.unref()
  closeSync(out)
  const pid = child.pid ?? 0
  const serverLog = () => (existsSync(LOG) ? readFileSync(LOG, 'utf8').trim() : '(the server wrote no log)')
  const deadline = Date.now() + 60_000
  while (!serverLog().includes('Listening on')) {
    if (child.exitCode !== null) throw new Error(`The headless browser server ended before it was ready. Its log:\n${serverLog()}`)
    if (Date.now() > deadline) {
      killTree(pid)
      throw new Error(`Timeout waiting for the headless browser server (60 s). Its log:\n${serverLog()}`)
    }
    await new Promise((resolve) => setTimeout(resolve, 100))
  }
  return pid
}
