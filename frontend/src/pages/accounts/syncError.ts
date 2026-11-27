import i18n from '../../i18n'
import type { ApiError } from '../../api/errors'

const ERROR_ID = /Fehler-ID\s+([0-9A-Fa-f]{10})/

/**
 * A sync failure reported by the server inside a status answer (`error` and `errorCode` of the sync status, or `lastError` of a stored
 * account, which has no code). Shaped like an API error, so the shared notice shows it complete, with copy button, code and error id.
 * Without a code from the server the generic `bank.sync_failed` is used.
 */
export function syncFailure(message: string | null | undefined, path?: string, code?: string | null): ApiError {
  const text = message?.trim() || (i18n.t('sync.unknown', { ns: 'bank' }) as string)
  return {
    code: code || 'bank.sync_failed',
    message: text,
    errorId: ERROR_ID.exec(text)?.[1]?.toUpperCase(),
    method: path ? 'GET' : undefined,
    path,
  }
}
