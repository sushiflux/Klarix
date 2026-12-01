// The Playwright server of the visible browser mode: ONE Chromium, launched with Playwright's launchServer (the browser is shared by every client
// that connects: the test workers of every phase), served on loopback only. It is started by the runner through WMI (Win32_Process.Create), so this
// process, and with it the Chromium it launches, is NOT a descendant of the runner's process tree. Windows only lets the process tree of the program
// the user is working in take the foreground; a browser from outside that tree cannot.
// A process created through WMI starts with a bare environment and without the runner's handles: it gets its settings from a JSON file (argument 1),
// writes its own pid and readiness next to it, and ends the browser with it when the runner is gone (no browser window is ever left behind) or when
// the stop file appears. Started with `node --require hosts.cjs`: the name host.docker.internal resolves to the host here too (route.fetch,
// page.request run in this process).
import { spawnSync } from 'node:child_process'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'

interface Config {
  port: number
  /** Endpoint path of the websocket, without a leading slash. */
  path: string
  /** Where the Playwright browsers live; unset = the default per-user cache. */
  browsersPath?: string
  /** Chromium arguments (scale factor, host mapping, window placement). */
  args: string[]
  runnerPid: number
  stopFile: string
  logFile: string
  /** Written when the server listens: { pid, serverPid }. */
  readyFile: string
}

const config = JSON.parse(readFileSync(process.argv[2], 'utf8')) as Config
// The browsers folder must be set before the library is loaded
if (config.browsersPath) process.env.PLAYWRIGHT_BROWSERS_PATH = config.browsersPath
const { chromium } = await import('playwright-core')

function log(message: string) {
  writeFileSync(config.logFile, `${new Date().toISOString()} ${message}\n`, { flag: 'a' })
}

function alive(pid: number): boolean {
  try {
    process.kill(pid, 0)
    return true
  } catch {
    return false
  }
}

/** Tells the runner why the browser could not start (it waits for this file or the ready file) and ends. */
function fail(reason: string): never {
  log(reason)
  writeFileSync(config.readyFile, JSON.stringify({ error: reason }))
  process.exit(1)
}

// What this process sees, as the first line of the log: the folder of the browsers it looks in and the Chromium it would start
const executable = chromium.executablePath()
log(`browsers folder: ${process.env.PLAYWRIGHT_BROWSERS_PATH ?? '(default of this user)'}; Chromium: ${executable}`)
if (!existsSync(executable)) {
  fail(
    `The browser server does not find Chromium at ${executable}. The runner and this server (started through WMI, outside the process tree of the runner) must look ` +
      'in the same folder: a folder below the profile (AppData) can look different to a process that runs inside a packaged app. Set PLAYWRIGHT_BROWSERS_PATH to a folder outside AppData.',
  )
}

let launched
try {
  launched = await chromium.launchServer({ headless: false, args: config.args, host: '127.0.0.1', port: config.port, wsPath: config.path })
} catch (error) {
  fail(`Chromium (${executable}) did not start: ${error instanceof Error ? error.message : String(error)}`)
}
const server = launched
const browserPid = server.process().pid ?? 0
log(`browser server listening on ${server.wsEndpoint()} (browser pid ${browserPid})`)
writeFileSync(config.readyFile, JSON.stringify({ pid: process.pid, serverPid: browserPid }))

let ending = false
async function end(code: number) {
  if (ending) return
  ending = true
  await server.close().catch(() => {})
  if (browserPid) spawnSync('taskkill', ['/PID', String(browserPid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' })
  process.exit(code)
}

server.on('close', () => void end(0))
setInterval(() => {
  if (existsSync(config.stopFile) || !alive(config.runnerPid)) void end(0)
}, 1000)
