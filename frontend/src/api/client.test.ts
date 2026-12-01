import axios, { AxiosError, type AxiosAdapter, type InternalAxiosRequestConfig } from 'axios'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { STORAGE_KEYS } from '../storage/keys'

// The client talks to window, localStorage and sessionStorage: small stand-ins keep this a plain node test.
const store = new Map<string, string>()
const session = new Map<string, string>()
const win = Object.assign(new EventTarget(), { location: { pathname: '/accounts', search: '?tab=x', href: '', assign: vi.fn() } })
const storage = (m: Map<string, string>) => ({
  getItem: (k: string) => m.get(k) ?? null,
  setItem: (k: string, v: string) => void m.set(k, v),
  removeItem: (k: string) => void m.delete(k),
})
vi.stubGlobal('window', win)
vi.stubGlobal('localStorage', storage(store))
vi.stubGlobal('sessionStorage', storage(session))

const { default: api, takeSessionNotice, AUTH_SIGNAL_EVENT, MAINTENANCE_EVENT } = await import('./client')
const { setLanguage } = await import('../i18n')

type Reply = { status: number; data?: unknown }
let calls: InternalAxiosRequestConfig[] = []
let script: (config: InternalAxiosRequestConfig, n: number) => Reply

const adapter: AxiosAdapter = (config) => {
  calls.push(config)
  const reply = script(config, calls.length)
  const response = { status: reply.status, statusText: '', data: reply.data ?? {}, headers: {}, config }
  return reply.status < 400 ? Promise.resolve(response) : Promise.reject(new AxiosError('failed', 'ERR_BAD_REQUEST', config, {}, response))
}
api.defaults.adapter = adapter
axios.defaults.adapter = adapter

beforeEach(() => {
  calls = []
  store.clear()
  session.clear()
  win.location.pathname = '/accounts'
  win.location.href = ''
  win.location.assign.mockClear()
})

const err = (status: number, code: string, message = 'm') => ({ status, data: { code, message } })

describe('api client', () => {
  it('sends the CSRF header and the bearer token', async () => {
    store.set(STORAGE_KEYS.token, 'T1')
    script = () => ({ status: 200 })
    await api.post('/x', {})
    expect(calls[0].headers['X-Klarix-Request']).toBe('1')
    expect(calls[0].headers.Authorization).toBe('Bearer T1')
    expect(calls[0].withCredentials).toBeUndefined()
  })

  it('sends the UI language as Accept-Language and follows a language switch on the very next request', async () => {
    script = () => ({ status: 200 })
    setLanguage('de')
    await api.get('/x')
    expect(calls[0].headers['Accept-Language']).toBe('de')
    setLanguage('en')
    await api.get('/x')
    expect(calls[1].headers['Accept-Language']).toBe('en')
    setLanguage('de')
  })

  it('sends Accept-Language on the token refresh as well', async () => {
    store.set(STORAGE_KEYS.token, 'old')
    setLanguage('en')
    script = (c) => {
      if (c.url === '/api/auth/refresh') return { status: 200, data: { token: 'new' } }
      return c.headers.Authorization === 'Bearer new' ? { status: 200 } : err(401, 'auth.token_expired')
    }
    await api.get('/accounts')
    const refresh = calls.find((c) => c.url === '/api/auth/refresh')
    expect(refresh?.headers['Accept-Language']).toBe('en')
    expect(calls.at(-1)?.headers['Accept-Language']).toBe('en')
    setLanguage('de')
  })

  it('refreshes once on auth.token_expired and repeats the request with the new token', async () => {
    store.set(STORAGE_KEYS.token, 'old')
    script = (c) => {
      if (c.url === '/api/auth/refresh') return { status: 200, data: { token: 'new' } }
      return c.headers.Authorization === 'Bearer new' ? { status: 200, data: { ok: true } } : err(401, 'auth.token_expired')
    }
    const r = await api.get('/accounts')
    expect(r.data).toEqual({ ok: true })
    expect(store.get(STORAGE_KEYS.token)).toBe('new')
    expect(calls.filter((c) => c.url === '/api/auth/refresh')).toHaveLength(1)
    expect(calls.find((c) => c.url === '/api/auth/refresh')?.headers['X-Klarix-Request']).toBe('1')
  })

  it('shares one refresh between parallel requests', async () => {
    store.set(STORAGE_KEYS.token, 'old')
    script = (c) => {
      if (c.url === '/api/auth/refresh') return { status: 200, data: { token: 'new' } }
      return c.headers.Authorization === 'Bearer new' ? { status: 200 } : err(401, 'auth.token_expired')
    }
    await Promise.all([api.get('/a'), api.get('/b'), api.get('/c')])
    expect(calls.filter((c) => c.url === '/api/auth/refresh')).toHaveLength(1)
  })

  it('retries the refresh once after auth.refresh_conflict', async () => {
    vi.useFakeTimers()
    let refreshes = 0
    script = (c) => {
      if (c.url === '/api/auth/refresh') return ++refreshes === 1 ? err(401, 'auth.refresh_conflict') : { status: 200, data: { token: 'n2' } }
      return c.headers.Authorization === 'Bearer n2' ? { status: 200 } : err(401, 'auth.token_expired')
    }
    const p = api.get('/a')
    await vi.advanceTimersByTimeAsync(400)
    await p
    vi.useRealTimers()
    expect(refreshes).toBe(2)
  })

  it('goes to the login without a refresh on auth.session_revoked and leaves the message', async () => {
    store.set(STORAGE_KEYS.token, 'old')
    script = () => err(401, 'auth.session_revoked', 'Deine Sitzung wurde beendet.')
    await expect(api.get('/a')).rejects.toBeTruthy()
    expect(calls.some((c) => c.url === '/api/auth/refresh')).toBe(false)
    expect(win.location.href).toBe('/login')
    expect(store.has(STORAGE_KEYS.token)).toBe(false)
    expect(session.get(STORAGE_KEYS.returnTo)).toBe('/accounts?tab=x')
    expect(takeSessionNotice()).toEqual({ code: 'auth.session_revoked', message: 'Deine Sitzung wurde beendet.' })
    expect(takeSessionNotice()).toBeNull()
  })

  it('shows the reuse message when the refresh reports auth.refresh_reused', async () => {
    script = (c) => (c.url === '/api/auth/refresh' ? err(401, 'auth.refresh_reused', 'Alle Sitzungen beendet.') : err(401, 'auth.token_expired'))
    await expect(api.get('/a')).rejects.toBeTruthy()
    expect(win.location.href).toBe('/login')
    expect(takeSessionNotice()?.code).toBe('auth.refresh_reused')
  })

  it('does not treat a wrong login as an expired session', async () => {
    script = () => err(401, 'auth.invalid_credentials')
    await expect(api.post('/auth/login', {})).rejects.toBeTruthy()
    expect(win.location.href).toBe('')
    expect(calls).toHaveLength(1)
  })

  it('logout goes straight to the server with an expired token: no refresh, no redirect, no throw', async () => {
    store.set(STORAGE_KEYS.token, 'expired')
    script = () => err(401, 'auth.token_expired')
    const { logout } = await import('./auth')
    await expect(logout()).resolves.toBeUndefined()
    expect(calls).toHaveLength(1)
    expect(calls[0].url).toBe('/auth/logout')
    expect(calls[0].headers['X-Klarix-Request']).toBe('1')
    expect(win.location.href).toBe('')
  })

  it('signals a forced password change and falls back to a hard navigation', async () => {
    const seen: string[] = []
    win.addEventListener(AUTH_SIGNAL_EVENT, (e) => seen.push((e as CustomEvent).detail.target))
    script = () => err(403, 'auth.password_change_required')
    await expect(api.get('/a')).rejects.toBeTruthy()
    expect(seen).toEqual(['/change-password'])
    expect(win.location.assign).toHaveBeenCalledWith('/change-password')
  })

  it('announces maintenance mode', async () => {
    let message = ''
    win.addEventListener(MAINTENANCE_EVENT, (e) => (message = (e as CustomEvent).detail.message))
    script = () => err(503, 'maintenance', 'Wartung bis 22 Uhr.')
    await expect(api.get('/a')).rejects.toBeTruthy()
    expect(message).toBe('Wartung bis 22 Uhr.')
  })
})
