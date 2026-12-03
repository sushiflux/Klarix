// The program under test: starts the published Klarix.exe as an inactive test window with its own data folder, connects Playwright to its
// WebView2 through the DevTools protocol and tears everything down again. Only processes started here are ever killed.
import { chromium, expect, type Browser, type Page } from '@playwright/test'
import { spawn, spawnSync, type ChildProcess } from 'node:child_process'
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync } from 'node:fs'
import { createServer, connect } from 'node:net'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { EXE, runEnv } from './config.ts'
import { addRoot, endRoot } from './watcher.ts'

/** Storage keys of the UI (frontend/src/storage/keys.ts): the language (the suite runs in German) and the live helper's "seen" record. */
const LANGUAGE_KEY = 'klarix_lang'
const HELPER_SEEN_KEY = 'klarix_helper_seen'
/** Every screen key of the live helper (ScreenHints.screen). The first-visit tour would cover the page and swallow clicks, so the suite marks all of it as seen. */
const HELPER_SCREENS = ['account', 'accounts', 'admin', 'anomalies', 'bank-setup', 'budget', 'categories', 'countdown', 'dashboard', 'debts', 'goals', 'transactions']

/** The program's page boots (window, server, edition answer, first draw) within this time even on a busy PC; a hang still fails after it. */
const BOOT_TIMEOUT = 60_000

export interface StartOptions {
  /** The data folder; omitted: a new temporary one (removed again by `cleanup`). */
  dataDir?: string
  args?: string[]
  env?: Record<string, string>
  /** Default true: the program listens for Playwright (WebView2 remote debugging). False: a start exactly as a person would do it, nothing attached. */
  remoteDebugging?: boolean
}

async function freePort(): Promise<number> {
  return await new Promise((done, fail) => {
    const server = createServer()
    server.once('error', fail)
    server.listen(0, '127.0.0.1', () => {
      const port = (server.address() as { port: number }).port
      server.close(() => done(port))
    })
  })
}

/** True when nothing listens on the loopback port. */
export async function portIsFree(port: number): Promise<boolean> {
  return await new Promise((done) => {
    const socket = connect({ port, host: '127.0.0.1' })
    socket.once('connect', () => { socket.destroy(); done(false) })
    socket.once('error', () => done(true))
  })
}

/** A new empty data folder in the system temp folder (never below %LOCALAPPDATA%\SushiFlux, which the program refuses in a test run). */
export function newDataDir(): string {
  return mkdtempSync(join(tmpdir(), 'klarix-desk-'))
}

export function removeDir(dir: string) {
  // The WebView2 helpers release their files a moment after the program has ended: rmSync retries on EBUSY/EPERM
  rmSync(dir, { recursive: true, force: true, maxRetries: 20, retryDelay: 250 })
}

export function isAlive(pid: number): boolean {
  try {
    process.kill(pid, 0)
    return true
  } catch (error) {
    return (error as NodeJS.ErrnoException).code === 'EPERM'
  }
}

export class Program {
  private browser?: Browser
  page!: Page
  exitCode: number | null | undefined
  readonly exited: Promise<number | null>
  private ended = false

  readonly child: ChildProcess
  readonly dataDir: string
  readonly ownsDataDir: boolean
  readonly cdpPort: number

  private constructor(child: ChildProcess, dataDir: string, ownsDataDir: boolean, cdpPort: number) {
    this.child = child
    this.dataDir = dataDir
    this.ownsDataDir = ownsDataDir
    this.cdpPort = cdpPort
    this.exited = new Promise((done) => {
      child.once('exit', (code) => {
        // The number may be reused by any other process from now on: the watcher must not count it as the program's
        endRoot(child.pid!)
        this.exitCode = code
        this.ended = true
        done(code)
      })
    })
  }

  get pid(): number {
    return this.child.pid!
  }

  get running(): boolean {
    return !this.ended
  }

  /** Starts the program as an inactive window on the chosen monitor. It is not connected yet: call `connect`. */
  static async start(options: StartOptions = {}): Promise<Program> {
    const run = runEnv()
    const ownsDataDir = !options.dataDir
    const dataDir = options.dataDir ?? newDataDir()
    const cdpPort = await freePort()
    const env: Record<string, string | undefined> = { ...process.env }
    // Nothing of the person's own setup (update feed, data folder, channel, WebView2 overrides) may leak into the run
    for (const key of Object.keys(env)) if (/^(KLARIX_|WEBVIEW2_)/i.test(key)) delete env[key]
    Object.assign(env, {
      KLARIX_DESKTOP_DATA_DIR: dataDir,
      KLARIX_DEV_MONITOR: run.monitor,
      KLARIX_TEST_WINDOW: 'inactive',
      ...(options.remoteDebugging === false ? {} : { WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${cdpPort}` }),
      ...options.env,
    })
    // No windowsHide: a hidden start would hide the window of the program as well. stdio is closed: the program is a window application.
    const child = spawn(EXE, options.args ?? [], { cwd: dirname(EXE), env, stdio: 'ignore' })
    await new Promise<void>((done, fail) => {
      child.once('spawn', () => done())
      child.once('error', fail)
    })
    addRoot(child.pid!)
    return new Program(child, dataDir, ownsDataDir, cdpPort)
  }

  /** Starts a program and connects to its page; resolves when the UI of the program is drawn. */
  static async launch(options: StartOptions = {}): Promise<Program> {
    const program = await Program.start(options)
    try {
      await program.connect()
    } catch (error) {
      await program.kill()
      throw error
    }
    return program
  }

  /** Connects Playwright to the WebView2 of the program, waits for the program's page and puts the browser storage into the suite's known state. */
  async connect() {
    await expect
      .poll(async () => {
        if (this.ended) throw new Error(`Klarix.exe ended before its window was there (exit code ${this.exitCode}). Log: ${join(this.dataDir, 'logs')}\n${this.logTail()}`)
        try {
          return (await fetch(`http://127.0.0.1:${this.cdpPort}/json/version`)).ok
        } catch {
          return false
        }
      }, { message: 'WebView2 remote debugging endpoint', timeout: 60_000, intervals: [250, 500, 1000] })
      .toBe(true)
    this.browser = await chromium.connectOverCDP(`http://127.0.0.1:${this.cdpPort}`)
    const context = this.browser.contexts()[0]
    if (!context) throw new Error('WebView2 offers no browser context')
    this.page = context.pages()[0] ?? (await context.waitForEvent('page'))
    // The program navigates from its loading view to the server's page: wait until the real UI is there
    await this.page.waitForURL(new RegExp(`^http://127\\.0\\.0\\.1:(?!${this.cdpPort}\\b)\\d+/`), { timeout: 90_000 })
    try {
      await expect(this.page.locator('html[data-shell="desktop"]')).toBeAttached({ timeout: BOOT_TIMEOUT })
      await this.resetStorage()
    } catch (error) {
      throw new Error(`${(error as Error).message}
--- the page when the start gave up ---
${await this.describePage()}
--- log of the program ---
${this.logTail()}`)
    }
  }

  /** What the page looks like right now (for failure messages of a start that hangs). */
  private async describePage(): Promise<string> {
    try {
      return await this.page.evaluate(() => `${location.href} readyState=${document.readyState} visibility=${document.visibilityState}
${document.body?.innerText.slice(0, 600) ?? '(no body)'}`)
    } catch (error) {
      return `(page not readable: ${(error as Error).message})`
    }
  }

  /** The origin of the page (the port is stored per data folder, so it is the same at every start of that folder). */
  get origin(): string {
    return new URL(this.page.url()).origin
  }

  /** German UI and the live helper's tour marked as seen: a known starting point. Nothing else is set; everything else is the program's own default. */
  private async resetStorage() {
    const needsReload = await this.page.evaluate(
      ([languageKey, helperKey, screens]) => {
        let changed = false
        if (localStorage.getItem(languageKey) !== 'de') { localStorage.setItem(languageKey, 'de'); changed = true }
        if (!localStorage.getItem(helperKey)) { localStorage.setItem(helperKey, JSON.stringify({ intro: true, screens })); changed = true }
        return changed
      },
      [LANGUAGE_KEY, HELPER_SEEN_KEY, HELPER_SCREENS] as const,
    )
    if (needsReload) {
      await this.page.reload()
      await expect(this.page.locator('html[data-shell="desktop"]')).toBeAttached({ timeout: BOOT_TIMEOUT })
    }
    await expect(this.page.locator('html')).toHaveAttribute('lang', 'de')
  }

  /** The complete host log of this run's data folder (every log file, oldest first); empty before the program wrote one. */
  hostLog(): string {
    try {
      const logs = join(this.dataDir, 'logs')
      if (!existsSync(logs)) return ''
      return readdirSync(logs).sort().map((name) => readFileSync(join(logs, name), 'utf8')).join('\n')
    } catch {
      return ''
    }
  }

  /**
   * The addresses the program would have opened in the default browser: a test run never starts the browser, it writes one host-log line
   * per address instead (desktop/Klarix.Desktop/Ui/ExternalLinks.cs).
   */
  externalOpens(): string[] {
    return [...this.hostLog().matchAll(/Extern geöffnet \(Test\): (\S+)/g)].map((match) => match[1]!)
  }

  /** The last lines of today's log of the program (for failure messages). */
  logTail(lines = 25): string {
    try {
      const logs = join(this.dataDir, 'logs')
      if (!existsSync(logs)) return '(no log folder)'
      const newest = readdirNewest(logs)
      return newest ? readFileSync(newest, 'utf8').split('\n').slice(-lines).join('\n') : '(no log file)'
    } catch (error) {
      return `(log not readable: ${(error as Error).message})`
    }
  }

  /** Lets go of the DevTools connection without touching the program. */
  async disconnect() {
    const browser = this.browser
    this.browser = undefined
    if (browser) await browser.close().catch(() => {})
  }

  /** Waits for the end of the process; false when it is still running after the time. */
  async waitForExit(timeoutMs: number): Promise<boolean> {
    if (this.ended) return true
    const result = await Promise.race([this.exited.then(() => true), new Promise<false>((done) => setTimeout(() => done(false), timeoutMs))])
    return result
  }

  /** Ends the program the hard way if it still runs (only the process this object started and its children). */
  async kill() {
    await this.disconnect()
    if (!this.ended && this.child.pid) {
      spawnSync('taskkill.exe', ['/PID', String(this.child.pid), '/T', '/F'], { windowsHide: true })
      await this.waitForExit(10_000)
    }
  }

  /** Ends the program and removes its data folder (when this object created it). */
  async cleanup() {
    await this.kill()
    if (this.ownsDataDir) removeDir(this.dataDir)
  }
}

function readdirNewest(dir: string): string | null {
  const files = readdirSync(dir).map((name) => join(dir, name)).filter((file) => statSync(file).isFile())
  files.sort((a, b) => statSync(b).mtimeMs - statSync(a).mtimeMs)
  return files[0] ?? null
}
