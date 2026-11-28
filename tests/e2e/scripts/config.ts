// Shared constants of the e2e stack. Node scripts and the Playwright config both import this file (plain TypeScript, no Playwright import).
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { existsSync, readFileSync } from 'node:fs'

const here = dirname(fileURLToPath(import.meta.url))

export const E2E_DIR = resolve(here, '..')
export const REPO_ROOT = resolve(E2E_DIR, '..', '..')
export const RUN_DIR = resolve(E2E_DIR, '.run')
export const STATE_FILE = resolve(RUN_DIR, 'stack.json')

// Fixed test ports of this project: backend, frontend (reverse proxy in front of the backend), Playwright server.
export const PORTS = { backend: 5326, frontend: 5327, playwright: 5328 } as const

export const PW_CONTAINER = 'klarix-e2e-pw'
export const PG_CONTAINER = 'klarix-e2e-pg'
export const PG_IMAGE = 'postgres:19'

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
 * Where the browser (inside the Playwright container) reaches the app. Docker Desktop (Windows, macOS) reaches the host through
 * host.docker.internal; on Linux the container uses the host network, so loopback works (and is a secure context there).
 */
export const BROWSER_HOST = process.env.E2E_BROWSER_HOST || (process.platform === 'linux' ? '127.0.0.1' : 'host.docker.internal')
export const BROWSER_URL = `http://${BROWSER_HOST}:${PORTS.frontend}`
/**
 * The same app as a secure context that WebAuthn / passkeys can work in. Always the host name "localhost", on every platform: an IP address such as
 * 127.0.0.1 is a secure context too, but the browser refuses it as a relying party ID (the ID must be a domain name), so a passkey ceremony there
 * never starts. Docker Desktop: the container offers the app as localhost through a relay (scripts/relay.ts), started by scripts/stack.ts.
 * Linux (host network): localhost is the host itself. E2E_BROWSER_SECURE_HOST overrides the name (to reproduce the IP case).
 */
export const BROWSER_SECURE_URL = `http://${process.env.E2E_BROWSER_SECURE_HOST || 'localhost'}:${PORTS.frontend}`
export const PW_WS_ENDPOINT = `ws://127.0.0.1:${PORTS.playwright}/klarix`

export interface StackState {
  dataDir: string
  /** Signing secret of the access tokens of this run (random per run). */
  jwtSecret: string
  /** Password of the first administrator of this run (random per run). */
  adminPassword: string
  /** Password given to the users the specs create (random per run). */
  userPassword: string
  pg: { host: string; port: number; user: string; password: string; database: string; external: boolean }
  pids: { backend?: number; proxy?: number }
  startedAt: string
}

export function readState(): StackState {
  if (!existsSync(STATE_FILE)) throw new Error(`The e2e stack is not running (no ${STATE_FILE}). Start it with "npm run stack:up" or use "npm test".`)
  return JSON.parse(readFileSync(STATE_FILE, 'utf8')) as StackState
}
