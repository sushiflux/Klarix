import { isAxiosError } from 'axios'
import i18n from '../i18n'
import { STORAGE_KEYS } from '../storage/keys'

/** Normalised error as the UI shows it. The server shape is { code, message, errorId, details?, fields? } (backend-api.md section 1). */
export type ApiError = {
  code: string
  message: string
  errorId?: string
  details?: string
  fields?: Record<string, string>
  status?: number
  retryAfter?: number
  method?: string
  path?: string
}

const t = (key: string, fallback: string) => i18n.t(key, { ns: 'errors', defaultValue: fallback }) as string

const isRecord = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null

const str = (v: unknown): string | undefined => (typeof v === 'string' && v.trim() ? v : undefined)

function isApiErrorShape(v: unknown): v is ApiError {
  return isRecord(v) && typeof v.code === 'string' && typeof v.message === 'string' && !('isAxiosError' in v)
}

const httpFallback = (status: number | undefined) =>
  t(`http.${status}`, `Die Anfrage ist fehlgeschlagen (HTTP ${status ?? '?'}).`)

/** Maps anything that was thrown (axios error, ApiError, Error, string) to an ApiError. Never throws. */
export function extractApiError(err: unknown): ApiError {
  if (isApiErrorShape(err)) return err

  if (isAxiosError(err)) {
    const status = err.response?.status
    const method = err.config?.method?.toUpperCase()
    const path = err.config?.url
    const base = { status, method, path }

    if (!err.response) {
      if (err.code === 'ECONNABORTED' || err.code === 'ETIMEDOUT') {
        return { ...base, code: 'network.timeout', message: t('network.timeout', 'Der Server hat nicht rechtzeitig geantwortet (Zeitüberschreitung).') }
      }
      return {
        ...base,
        code: 'network.unreachable',
        message: t('network.unreachable', 'Server nicht erreichbar. Prüfe deine Verbindung und ob Klarix läuft.'),
        details: err.message,
      }
    }

    const data: unknown = err.response.data
    const retryHeader = Number(err.response.headers?.['retry-after'])
    const retryAfter = Number.isFinite(retryHeader) && retryHeader > 0 ? retryHeader : undefined

    if (isRecord(data) && typeof data.code === 'string') {
      const fields = isRecord(data.fields)
        ? (Object.fromEntries(Object.entries(data.fields).filter(([, v]) => typeof v === 'string')) as Record<string, string>)
        : undefined
      return {
        ...base,
        retryAfter,
        code: data.code,
        message: str(data.message) ?? httpFallback(status),
        errorId: str(data.errorId),
        details: str(data.details),
        fields,
      }
    }

    // Not the Klarix error shape (reverse proxy page, old backend, plain text): still say as much as is known.
    const text = typeof data === 'string' && data.trim() && data.length < 400 && !data.trimStart().startsWith('<') ? data.trim() : undefined
    return { ...base, retryAfter, code: `http.${status}`, message: text ?? httpFallback(status) }
  }

  if (err instanceof Error) {
    return { code: 'client.unknown', message: err.message || t('client.unknown', 'Unbekannter Fehler.'), details: err.stack }
  }
  if (typeof err === 'string' && err.trim()) return { code: 'client.unknown', message: err }
  return { code: 'client.unknown', message: t('client.unknown', 'Unbekannter Fehler.') }
}

export const isApiCode = (err: unknown, code: string) => extractApiError(err).code === code

// ── Session notice (shown on the login page after the server ended the session) ──

const NOTICE_KEY = STORAGE_KEYS.sessionNotice

export function storeSessionNotice(notice: { code: string; message: string }) {
  try {
    sessionStorage.setItem(NOTICE_KEY, JSON.stringify(notice))
  } catch {
    /* storage refused: the notice is simply lost */
  }
}

/** Reads and clears the notice left by the API client (e.g. "all sessions were ended"). */
export function takeSessionNotice(): { code: string; message: string } | null {
  try {
    const raw = sessionStorage.getItem(NOTICE_KEY)
    if (!raw) return null
    sessionStorage.removeItem(NOTICE_KEY)
    const v: unknown = JSON.parse(raw)
    return isRecord(v) && typeof v.code === 'string' && typeof v.message === 'string' ? { code: v.code, message: v.message } : null
  } catch {
    return null
  }
}
