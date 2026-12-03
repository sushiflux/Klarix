// Shared constants of the e2e stack. Node scripts and the Playwright config both import this file (plain TypeScript, no Playwright import).
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { existsSync, readFileSync } from 'node:fs'

const here = dirname(fileURLToPath(import.meta.url))

export const E2E_DIR = resolve(here, '..')
export const REPO_ROOT = resolve(E2E_DIR, '..', '..')
export const RUN_DIR = resolve(E2E_DIR, '.run')
export const STATE_FILE = resolve(RUN_DIR, 'stack.json')
// The folder shared with the (absent) updater, and the release feed file the proxy serves as the GitHub releases list (specs write both)
export const UPDATE_DIR = resolve(RUN_DIR, 'update')
export const FEED_PATH = resolve(RUN_DIR, 'update-feed.json')
// The published backend: a spec may drop an appsettings.Production.json next to its binaries (the host reloads it) to switch the platform
export const APP_DIR = resolve(RUN_DIR, 'publish')

// Fixed test ports of this project: backend, frontend (reverse proxy in front of the backend), Playwright server.
export const PORTS = { backend: 5326, frontend: 5327, playwright: 5328 } as const

/** Chromium argument of every browser of the suite: the browser reaches the app under the name the specs use (a mapping inside the browser, no hosts file, no app change). */
export const HOST_MAP_ARG = '--host-resolver-rules=MAP host.docker.internal 127.0.0.1'

/** The one SQLite file of the app in its data folder (the app fixes the name; the suite reads it for what the product offers no way to do). */
export const DB_FILE_NAME = 'klarix.db'

/**
 * The first administrator, created through the setup code by the "setup" project. The user name is fixed; the password is generated per run
 * (scripts/stack.ts) and read from the run state, so no password is written into any file.
 */
export const ADMIN = {
  username: 'e2e-admin',
  get password(): string {
    return readState().adminPassword
  },
}

/** Where the host-side code (API helpers, Node) reaches the app: through the proxy, like a browser would. */
export const API_URL = `http://127.0.0.1:${PORTS.frontend}`

/**
 * Where the browser reaches the app. The browser runs on this machine (scripts/browser.ts, scripts/visible/server.ts); on Windows and macOS it
 * reaches the app under the name host.docker.internal (a Chromium argument maps it to 127.0.0.1; plain http, so no secure context), on Linux
 * under the loopback address (which is a secure context there).
 */
export const BROWSER_HOST = process.env.E2E_BROWSER_HOST || (process.platform === 'linux' ? '127.0.0.1' : 'host.docker.internal')
export const BROWSER_URL = `http://${BROWSER_HOST}:${PORTS.frontend}`
/**
 * The same app as a secure context that WebAuthn / passkeys can work in. Always the host name "localhost", on every platform: an IP address such as
 * 127.0.0.1 is a secure context too, but the browser refuses it as a relying party ID (the ID must be a domain name), so a passkey ceremony there
 * never starts. The browser runs on this machine, so localhost is the host itself. E2E_BROWSER_SECURE_HOST overrides the name (to reproduce the IP case).
 */
export const BROWSER_SECURE_URL = `http://${process.env.E2E_BROWSER_SECURE_HOST || 'localhost'}:${PORTS.frontend}`
/**
 * Visible mode (scripts/visible/visible.ts): the browser is ONE real Chromium window on the secondary monitor, served by a Playwright server on the host
 * instead of the headless one (scripts/browser.ts). scripts/run.ts sets these variables for the Playwright run: the flag and the server address. Both
 * browsers reach the app under the same host names (a Chromium argument maps host.docker.internal).
 */
export const VISIBLE = process.env.E2E_VISIBLE === '1'
export const VISIBLE_WS_ENDPOINT = process.env.E2E_VISIBLE_WS ?? ''
/** Milliseconds the browser waits after every action, so a person can follow the steps (visible mode only; default 0). */
export const SLOW_MO = Number(process.env.E2E_SLOWMO || 0)

export const PW_WS_ENDPOINT = VISIBLE ? VISIBLE_WS_ENDPOINT : `ws://127.0.0.1:${PORTS.playwright}/klarix`

export interface StackState {
  /** The data folder of the app: its SQLite file (DB_FILE_NAME) lives here. */
  dataDir: string
  /** Signing secret of the access tokens of this run (random per run). */
  jwtSecret: string
  /** Password of the first administrator of this run (random per run). */
  adminPassword: string
  /** Password given to the users the specs create (random per run). */
  userPassword: string
  /** Processes of the stack: the backend, the reverse proxy and (when it runs) the headless browser server. */
  pids: { backend?: number; proxy?: number; browser?: number }
  startedAt: string
}

export function readState(): StackState {
  if (!existsSync(STATE_FILE)) throw new Error(`The e2e stack is not running (no ${STATE_FILE}). Start it with "npm run stack:up" or use "npm test".`)
  return JSON.parse(readFileSync(STATE_FILE, 'utf8')) as StackState
}
