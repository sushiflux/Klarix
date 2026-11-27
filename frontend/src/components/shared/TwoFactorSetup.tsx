import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { ShieldCheck } from 'lucide-react'
import { setupTwoFactor, confirmTwoFactor, type TwoFactorSetup as TwoFactorSetupData } from '../../api/twoFactor'
import { isStepUpCancelled, useStepUp } from '../dialogs/useStepUp'
import { oneTimeCode, required } from '../../lib/rules'
import { useFormValidation } from '../../hooks/useFormValidation'
import Field from '../form/Field'
import LoadingButton from '../controls/LoadingButton'
import ErrorNotice from '../feedback/ErrorNotice'
import CopyButton from '../feedback/CopyButton'

interface Props {
  // A forced first setup (admin setting "2FA required") has no way to cancel: the user must get through it before the app can be used.
  // A voluntary setup from the account page may be cancelled.
  forced?: boolean
  // TOTP is already active and gets replaced: the server asks for a fresh confirmation first and keeps the current one until the new code is confirmed.
  replacing?: boolean
  onDone: () => void
  onCancel?: () => void
}

export default function TwoFactorSetup({ forced = false, replacing = false, onDone, onCancel }: Props) {
  const { t } = useTranslation('shared')
  const { t: tDialogs } = useTranslation('dialogs')
  const keyId = useId()
  const { run: withStepUp } = useStepUp()
  const [setup, setSetup] = useState<TwoFactorSetupData | null>(null)
  const [code, setCode] = useState('')
  const [startError, setStartError] = useState<unknown>(null)
  const [confirmError, setConfirmError] = useState<unknown>(null)
  const [loading, setLoading] = useState(false)
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null)

  const form = useFormValidation({ code: [required(), oneTimeCode(6)] }, { code })

  // The server generates a NEW secret on every setup call and overwrites the previous one. StrictMode's doubled effect (or a
  // remount) would race two requests: the QR code shown would come from another answer than the one that ends up stored, and the
  // user would scan a secret the server does not have. So the request is made once per mounted instance.
  const setupRequested = useRef(false)
  useEffect(() => {
    if (setupRequested.current) return
    setupRequested.current = true
    const start = replacing ? withStepUp(setupTwoFactor) : setupTwoFactor()
    start.then(setSetup).catch((e) => {
      if (isStepUpCancelled(e)) onCancel?.()
      else setStartError(e)
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps -- runs exactly once per mounted instance (see above)
  }, [])

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (loading || !form.attempt()) return
    setLoading(true)
    setConfirmError(null)
    try {
      const r = await confirmTwoFactor(code.replace(/\s/g, ''))
      setRecoveryCodes(r.recoveryCodes)
    } catch (err) {
      setConfirmError(err)
    } finally {
      setLoading(false)
    }
  }

  if (recoveryCodes) {
    return (
      <div className="cl-tfa">
        <h3 className="cl-tfa-heading">{t('twofa.activeTitle')}</h3>
        <p className="cl-tfa-text">{t('twofa.recoveryText')}</p>
        <ul className="cl-tfa-codes" aria-label={t('twofa.recoveryList')}>
          {recoveryCodes.map((c) => <li key={c}>{c}</li>)}
        </ul>
        <div className="cl-form-actions">
          <CopyButton text={recoveryCodes.join('\n')} label={t('twofa.copyCodes')} />
          <button type="button" className="cl-btn cl-btn-primary" onClick={onDone}>{t('twofa.done')}</button>
        </div>
      </div>
    )
  }

  return (
    <div className="cl-tfa">
      <p className="cl-tfa-text">{t(replacing ? 'twofa.introReplace' : 'twofa.intro')}</p>
      {startError != null && <ErrorNotice error={startError} title={t('twofa.startFailed')} />}
      {/* The QR box keeps its size while the code loads, so nothing moves when it appears */}
      <div className="cl-tfa-qr">
        {setup && <img src={setup.qrCodeDataUri} alt={t('twofa.qrAlt')} width={180} height={180} />}
      </div>
      {setup && (
        <div className="cl-field">
          <label htmlFor={keyId}>{t('twofa.manualKey')}</label>
          <input id={keyId} className="cl-input cl-tfa-key" readOnly value={setup.manualEntryKey} onFocus={(e) => e.currentTarget.select()} />
        </div>
      )}
      <form onSubmit={submit} noValidate className="cl-tfa-form">
        <Field
          {...form.field('code')}
          label={t('twofa.code')}
          value={code}
          onChange={(v) => { setCode(v); setConfirmError(null) }}
          inputMode="numeric"
          autoComplete="one-time-code"
          placeholder="123456"
          autoFocus
        />
        {confirmError != null && <ErrorNotice error={confirmError} title={t('twofa.confirmFailed')} />}
        <div className="cl-form-actions">
          {onCancel && !forced && (
            <button type="button" className="cl-btn cl-btn-ghost" onClick={onCancel}>{tDialogs('cancel')}</button>
          )}
          <LoadingButton type="submit" className="cl-btn cl-add-accent" loading={loading} disabled={!setup}>
            <ShieldCheck size={15} aria-hidden /> {t('twofa.confirm')}
          </LoadingButton>
        </div>
      </form>
    </div>
  )
}
