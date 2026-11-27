import i18n from '../../i18n'
import type { ApiError } from '../../api/errors'

/** Headline for an error: by code from errors.json, otherwise the generic one. */
export function titleForError(error: ApiError): string {
  const found = i18n.t(`codes.${error.code}`, { ns: 'errors', defaultValue: '', returnObjects: true }) as unknown
  return typeof found === 'string' && found ? found : (i18n.t('generic.title', { ns: 'errors' }) as string)
}

/** The complete text the copy button puts on the clipboard: message, details, code, error id, app version and time. */
export function buildErrorReport(error: ApiError, title: string): string {
  const t = (k: string) => i18n.t(`notice.${k}`, { ns: 'errors' }) as string
  const lines = [`${title} (${error.code})`, error.message]
  if (error.fields && Object.keys(error.fields).length) {
    for (const [k, v] of Object.entries(error.fields)) lines.push(`  ${k || '-'}: ${v}`)
  }
  lines.push('')
  lines.push(`${t('code')}: ${error.code}`)
  if (error.errorId) lines.push(`${t('errorId')}: ${error.errorId}`)
  if (error.status) lines.push(`${t('status')}: ${error.status}`)
  if (error.method || error.path) lines.push(`${t('request')}: ${[error.method, error.path].filter(Boolean).join(' ')}`)
  lines.push(`${t('version')}: ${__APP_VERSION__} (${__APP_CHANNEL__})`)
  lines.push(`${t('time')}: ${new Date().toISOString()}`)
  if (error.details) lines.push('', `${t('details')}:`, error.details)
  return lines.join('\n')
}
