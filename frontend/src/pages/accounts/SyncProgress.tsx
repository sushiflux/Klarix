import { useState } from 'react'
import { Trans, useTranslation } from 'react-i18next'
import { CellSignalHigh } from '@phosphor-icons/react'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import Field from '../../components/form/Field'
import { maxLength, validate } from '../../lib/rules'
import type { SyncState } from './useBankSync'

interface Props {
  state: SyncState
  onSubmitTan: (tan: string) => void
  /** Offers "try again" on a failure. */
  onRetry?: () => void
  /** Headline of a failure; defaults to the generic sync failure. */
  failedTitle?: string
}

const TAN_RULES = [maxLength(64)]

/**
 * What a bank synchronisation is doing right now: progress text, the confirmation request of the bank (app confirmation or TAN input)
 * and a failure as the shared notice (complete, with the server's code, copyable).
 */
export default function SyncProgress({ state, onSubmitTan, onRetry, failedTitle }: Props) {
  const { t } = useTranslation('bank')
  const [tan, setTan] = useState('')

  if (state.phase === 'error' && state.error) {
    return <ErrorNotice error={state.error} title={failedTitle ?? t('sync.failedTitle')} onRetry={onRetry} />
  }

  const tanPending = state.phase === 'tan'
  const text = state.phase === 'starting' ? t('sync.starting') : t('sync.running')
  const tanBlocked = validate(tan, TAN_RULES).error !== null

  return (
    <div className="cl-bank-progress">
      <div className="cl-bank-progress-line" role="status">
        <span className="cl-bank-progress-spinner cl-spin" aria-hidden />
        <ReservedMessage lines={2} reserve={[t('sync.starting'), t('sync.running')]}>{text}</ReservedMessage>
      </div>

      {tanPending && state.tanMedium && (
        <div className="cl-bank-confirm" role="alert">
          <div className="cl-bank-confirm-title"><CellSignalHigh size={16} aria-hidden /> {t('sync.tanTitle')}</div>
          <p><Trans i18nKey="sync.tanMedium" ns="bank" values={{ medium: state.tanMedium }} components={{ b: <strong /> }} /></p>
        </div>
      )}

      {tanPending && !state.tanMedium && (
        <form
          className="cl-bank-confirm"
          noValidate
          onSubmit={(e) => {
            e.preventDefault()
            if (tanBlocked) return
            onSubmitTan(tan)
            setTan('')
          }}
        >
          <div className="cl-bank-confirm-title"><CellSignalHigh size={16} aria-hidden /> {t('sync.tanTitle')}</div>
          <p>{t('sync.tanManual')}</p>
          <Field
            name="tan"
            label={t('sync.tanLabel')}
            value={tan}
            onChange={setTan}
            rules={TAN_RULES}
            placeholder={t('sync.tanPh')}
            hint={t('sync.tanHint')}
            inputMode="numeric"
            autoComplete="off"
            autoFocus
          />
          <div className="cl-bank-actions">
            <button type="submit" className="cl-btn cl-btn-primary" disabled={tanBlocked}>{t('sync.tanSubmit')}</button>
          </div>
        </form>
      )}
    </div>
  )
}
