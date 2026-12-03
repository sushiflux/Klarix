import axios, { isCancel, type AxiosError, type InternalAxiosRequestConfig } from 'axios'
import { extractApiError, storeSessionNotice, takeSessionNotice, type ApiError } from './errors'
import { clearStepUp, getStepUpToken } from './stepUp'
import { STORAGE_KEYS } from '../storage/keys'
import { currentLanguage } from '../i18n'

export { takeSessionNotice }

// Same origin in every real topology (Caddy, Vite proxy, the Windows program, the backend serving the build), so no withCredentials and no CORS.
// The CSRF header is required by the server on every non-GET request; harmless on GET.
const api = axios.create({ baseURL: '/api', headers: { 'X-Klarix-Request': '1' } })

type RetriableConfig = InternalAxiosRequestConfig & { _retry?: boolean }

// ── Window events (the frame listens, the building blocks react) ─────────────

export const AUTH_SIGNAL_EVENT = 'klarix:auth-signal'
export const MAINTENANCE_EVENT = 'klarix:maintenance'
export const NETWORK_ERROR_EVENT = 'klarix:network-error'
// Windows program only: the server refused a request that did not come from the program window (403 desktop.access_denied)
export const DESKTOP_DENIED_EVENT = 'klarix:desktop-denied'

export type AuthSignalDetail = { code: string; target: '/change-password' | '/setup-2fa' }

const SAFE_METHODS = new Set(['get', 'head', 'options'])
const wait = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms))

// ── Refresh (one shared attempt for all requests that fail at the same time) ──

type RefreshResult = { token: string } | { error: ApiError }
let refreshPromise: Promise<RefreshResult> | null = null

async function refreshOnce(): Promise<RefreshResult> {
  try {
    const r = await axios.post<{ token: string }>('/api/auth/refresh', {}, { headers: { 'X-Klarix-Request': '1', 'Accept-Language': currentLanguage() } })
    localStorage.setItem(STORAGE_KEYS.token, r.data.token)
    return { token: r.data.token }
  } catch (e) {
    return { error: extractApiError(e) }
  }
}

async function doRefresh(): Promise<RefreshResult> {
  let result = await refreshOnce()
  // Another tab rotated the cookie a moment ago: retry once after a short pause
  if ('error' in result && result.error.code === 'auth.refresh_conflict') {
    await wait(300)
    result = await refreshOnce()
  }
  return result
}

function endSession(notice?: ApiError) {
  localStorage.removeItem(STORAGE_KEYS.token)
  localStorage.removeItem(STORAGE_KEYS.user)
  clearStepUp()
  if (notice) storeSessionNotice({ code: notice.code, message: notice.message })
  if (window.location.pathname.startsWith('/login')) return
  try {
    sessionStorage.setItem(STORAGE_KEYS.returnTo, window.location.pathname + window.location.search)
  } catch {
    /* storage refused: the login simply starts at the start page */
  }
  window.location.href = '/login'
}

function signalAuthRequired(code: string, target: AuthSignalDetail['target']) {
  if (window.location.pathname === target) return
  const event = new CustomEvent<AuthSignalDetail>(AUTH_SIGNAL_EVENT, { detail: { code, target }, cancelable: true })
  // A listener that navigates itself (router) calls preventDefault(); otherwise a hard navigation is the fallback.
  if (window.dispatchEvent(event)) window.location.assign(target)
}

// ── Interceptors ─────────────────────────────────────────────────────────────

api.interceptors.request.use((config) => {
  // The server answers in the UI language; read per request so the next call after a language switch already uses the new one.
  config.headers['Accept-Language'] = currentLanguage()
  const token = localStorage.getItem(STORAGE_KEYS.token)
  if (token) config.headers.Authorization = `Bearer ${token}`
  if (!SAFE_METHODS.has((config.method ?? 'get').toLowerCase())) {
    const stepUp = getStepUpToken()
    if (stepUp) config.headers['X-Klarix-StepUp'] = stepUp
  }
  return config
})

api.interceptors.response.use(
  (r) => r,
  async (err: AxiosError) => {
    if (isCancel(err)) return Promise.reject(err)

    const original = err.config as RetriableConfig | undefined
    const status = err.response?.status
    const isAuthEndpoint = typeof original?.url === 'string' && original.url.startsWith('/auth/')

    if (!err.response) {
      window.dispatchEvent(new CustomEvent(NETWORK_ERROR_EVENT))
      return Promise.reject(err)
    }

    const apiError = extractApiError(err)

    // A 5xx that is not in the Klarix error shape comes from a proxy or gateway in front of a dead backend (e.g. the dev proxy answering 500):
    // let the status layer check whether the server is reachable at all.
    if ((status ?? 0) >= 500 && apiError.code.startsWith('http.')) {
      window.dispatchEvent(new CustomEvent(NETWORK_ERROR_EVENT))
    }

    if (status === 401 && !isAuthEndpoint && original) {
      // Only an expired (or unknown/legacy) token is worth a refresh; a revoked session is not.
      const refreshable = !original._retry && apiError.code !== 'auth.session_revoked'
      if (refreshable) {
        original._retry = true
        refreshPromise ??= doRefresh().finally(() => {
          refreshPromise = null
        })
        const result = await refreshPromise
        if ('token' in result) {
          original.headers.Authorization = `Bearer ${result.token}`
          return api(original)
        }
        // "All sessions were ended" must be told to the user; the other refresh failures are a plain expiry.
        endSession(result.error.code === 'auth.refresh_reused' ? result.error : undefined)
        return Promise.reject(err)
      }
      endSession(apiError.code === 'auth.session_revoked' ? apiError : undefined)
      return Promise.reject(err)
    }

    if (status === 403) {
      if (apiError.code === 'desktop.access_denied') window.dispatchEvent(new CustomEvent(DESKTOP_DENIED_EVENT, { detail: { message: apiError.message } }))
      else if (apiError.code === 'auth.password_change_required') signalAuthRequired(apiError.code, '/change-password')
      else if (apiError.code === 'auth.two_factor_setup_required') signalAuthRequired(apiError.code, '/setup-2fa')
    }

    if (status === 503 && apiError.code === 'maintenance') {
      window.dispatchEvent(new CustomEvent(MAINTENANCE_EVENT, { detail: { message: apiError.message } }))
    }

    return Promise.reject(err)
  },
)

export default api
