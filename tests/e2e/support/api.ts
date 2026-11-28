// Host-side API client (Node fetch) for test data and for signing a browser session in without going through the UI.
// Every request goes through the e2e proxy with the header x-e2e-client-ip, so the backend's per-address rate limits (kept switched on)
// count per test instead of per suite.
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { ADMIN, API_URL, readState } from '../scripts/config.ts'

export interface ApiResult<T = any> {
  status: number
  body: T
  headers: Headers
}

export interface LoginData {
  token: string
  userId: number
  username: string
  displayName: string
  role: string
  mustChangePassword: boolean
  mustSetup2FA: boolean
  showCountdown: boolean
}

export interface Session {
  data: LoginData
  /** Value of the httpOnly refresh cookie, null when the server did not set one. */
  refreshCookie: string | null
}

// Client addresses must be unique per process, not only per worker slot: a restarted worker (after a failed test) or a second run against
// the same stack within five minutes must not land in a rate-limit bucket that is already in use.
const processKey = Math.floor(Math.random() * 65_536)
let ipCounter = 0

/** A fresh client address for rate limiting: 10.<random per process>.<counter>. The worker number is only mixed in for readability of logs. */
export function nextClientIp(worker: number): string {
  ipCounter += 1
  const high = (processKey >> 8) & 255
  const low = ((processKey & 255) + Math.floor(ipCounter / 254) + worker) % 256
  return `10.${high}.${low}.${(ipCounter % 254) + 1}`
}

export class ApiClient {
  token: string | null = null
  private stepUpToken: { value: string; until: number } | null = null

  readonly ip: string

  constructor(ip: string) {
    this.ip = ip
  }

  async call<T = any>(method: string, path: string, body?: unknown, extraHeaders: Record<string, string> = {}): Promise<ApiResult<T>> {
    const headers: Record<string, string> = { 'x-e2e-client-ip': this.ip, 'X-Klarix-Request': '1', ...extraHeaders }
    if (body !== undefined) headers['content-type'] = 'application/json'
    if (this.token) headers.authorization = `Bearer ${this.token}`
    const response = await fetch(`${API_URL}/api${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body), redirect: 'manual' })
    const text = await response.text()
    let parsed: any = text
    try {
      parsed = text ? JSON.parse(text) : null
    } catch {
      /* not JSON */
    }
    return { status: response.status, body: parsed, headers: response.headers }
  }

  /** Like call(), but a non-2xx answer is an error carrying the full body (tests should never swallow it). */
  async ok<T = any>(method: string, path: string, body?: unknown, extraHeaders: Record<string, string> = {}): Promise<T> {
    const result = await this.call<T>(method, path, body, extraHeaders)
    if (result.status < 200 || result.status >= 300) throw new Error(`${method} ${path} -> ${result.status} ${JSON.stringify(result.body)}`)
    return result.body
  }

  async login(username: string, password: string): Promise<Session> {
    const result = await this.call<LoginData>('POST', '/auth/login', { username, password })
    if (result.status !== 200) throw new Error(`login of ${username} failed: ${result.status} ${JSON.stringify(result.body)}`)
    this.token = result.body.token
    const cookie = result.headers.getSetCookie().map((c) => c.split(';')[0]).find((c) => c.startsWith('klarix_refresh='))
    return { data: result.body, refreshCookie: cookie ? cookie.slice('klarix_refresh='.length) : null }
  }

  /** Step-up token for the protected admin calls (valid 5 minutes, cached). */
  async withStepUp(password: string): Promise<Record<string, string>> {
    if (!this.stepUpToken || this.stepUpToken.until < Date.now() + 15_000) {
      const result = await this.ok<{ stepUpToken: string; expiresInSeconds: number }>('POST', '/auth/step-up', { password })
      this.stepUpToken = { value: result.stepUpToken, until: Date.now() + result.expiresInSeconds * 1000 }
    }
    return { 'X-Klarix-StepUp': this.stepUpToken.value }
  }
}

// ── The administrator of the run ─────────────────────────────────────────────────────────────────────────────────────

const admins = new Map<number, Promise<ApiClient>>()

/** A signed-in client of the first administrator, one per worker (own address, own step-up token). */
export function adminClient(worker: number): Promise<ApiClient> {
  let existing = admins.get(worker)
  if (!existing) {
    existing = (async () => {
      const client = new ApiClient(nextClientIp(worker))
      await client.login(ADMIN.username, ADMIN.password)
      return client
    })()
    admins.set(worker, existing)
  }
  return existing
}

export interface NewUser {
  username: string
  password: string
  displayName?: string
  role?: 'Benutzer' | 'Administrator'
  mustChangePassword?: boolean
}

/** The password of the users the specs create: generated per run (scripts/stack.ts), the same for every worker. */
export const USER_PASSWORD = readState().userPassword
/** A second valid password for tests that change it (built from the first one). */
export const CHANGED_PASSWORD = `${USER_PASSWORD}-changed`

/** Creates a user through the admin API (with step-up), like an administrator would in the user admin. */
export async function createUser(worker: number, user: NewUser) {
  const admin = await adminClient(worker)
  const headers = await admin.withStepUp(ADMIN.password)
  return admin.ok<{ id: number; username: string }>('POST', '/users', {
    username: user.username,
    password: user.password,
    displayName: user.displayName ?? user.username,
    email: null,
    role: user.role ?? 'Benutzer',
    mustChangePassword: user.mustChangePassword ?? false,
  }, headers)
}

/** A plain account (the bank-connection flow is the only way to create one in the UI, the API still takes a bare account). */
export async function createAccount(client: ApiClient, name = 'Girokonto E2E', balance = 1500) {
  return client.ok<{ id: number; name: string }>('POST', '/accounts', { name, type: 'Girokonto', color: '#3457d5', isDefault: true, currentBalance: balance })
}

/** The one-time setup code of the fresh instance, as written by the backend into its data folder. */
export function readSetupCode(): string {
  return readFileSync(join(readState().dataDir, 'setup-code.txt'), 'utf8').trim()
}
