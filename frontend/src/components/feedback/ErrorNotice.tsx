import { useId, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CaretDown, WarningCircle } from '@phosphor-icons/react'
import { extractApiError } from '../../api/errors'
import CopyButton from './CopyButton'
import { buildErrorReport, titleForError } from './errorReport'

interface Props {
  /** Anything that was thrown, or an already normalised ApiError. */
  error: unknown
  /** What failed ("Notiz konnte nicht gespeichert werden"). Default: by error code. */
  title?: string
  onRetry?: () => void
  className?: string
}

/**
 * Error display per the UI rules: a headline that stays visible (what failed, with the error code), the specific message below it
 * (always complete, wrapping), an arrow that unfolds the technical details, and a copy button that copies everything also while collapsed.
 */
export default function ErrorNotice({ error, title, onRetry, className = '' }: Props) {
  const { t } = useTranslation('errors')
  const [open, setOpen] = useState(false)
  const detailsId = useId()
  const apiError = useMemo(() => extractApiError(error), [error])
  const headline = title ?? titleForError(apiError)
  const fieldEntries = apiError.fields ? Object.entries(apiError.fields) : []
  const version = `${__APP_VERSION__} (${__APP_CHANNEL__})`

  return (
    <div className={`cl-notice cl-notice--error ${className}`.trim()} role="alert">
      <div className="cl-notice-head">
        <WarningCircle className="cl-notice-icon" size={20} weight="fill" aria-hidden />
        <div className="cl-notice-text">
          <div className="cl-notice-title">
            {headline} <code className="cl-notice-code">{apiError.code}</code>
          </div>
          <p className="cl-notice-message">{apiError.message}</p>
          {fieldEntries.length > 0 && (
            <ul className="cl-notice-fields">
              {fieldEntries.map(([k, v]) => (
                <li key={k}>{k ? <strong>{k}: </strong> : null}{v}</li>
              ))}
            </ul>
          )}
          {onRetry && (
            <button type="button" className="cl-notice-retry" onClick={onRetry}>
              {t('notice.retry')}
              {apiError.retryAfter ? ` (${t('notice.retryAfter', { seconds: apiError.retryAfter })})` : ''}
            </button>
          )}
        </div>
        <div className="cl-notice-actions">
          <CopyButton text={() => buildErrorReport(apiError, headline)} />
          <button
            type="button"
            className="cl-notice-toggle"
            aria-expanded={open}
            aria-controls={detailsId}
            aria-label={open ? t('notice.hideDetails') : t('notice.showDetails')}
            onClick={() => setOpen((v) => !v)}
          >
            <CaretDown size={16} aria-hidden data-open={open} />
          </button>
        </div>
      </div>
      <div id={detailsId} className="cl-notice-details" data-open={open}>
        <div className="cl-notice-details-inner">
          <dl className="cl-notice-dl">
            <dt>{t('notice.code')}</dt>
            <dd>{apiError.code}</dd>
            {apiError.errorId && (<><dt>{t('notice.errorId')}</dt><dd>{apiError.errorId}</dd></>)}
            {apiError.status ? (<><dt>{t('notice.status')}</dt><dd>{apiError.status}</dd></>) : null}
            {(apiError.method || apiError.path) && (<><dt>{t('notice.request')}</dt><dd>{[apiError.method, apiError.path].filter(Boolean).join(' ')}</dd></>)}
            <dt>{t('notice.version')}</dt>
            <dd>{version}</dd>
          </dl>
          {apiError.details && (
            <>
              <div className="cl-notice-details-label">{t('notice.details')}</div>
              <pre className="cl-notice-pre">{apiError.details}</pre>
            </>
          )}
        </div>
      </div>
    </div>
  )
}
