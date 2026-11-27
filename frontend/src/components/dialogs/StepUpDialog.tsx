import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { ShieldCheck, WarningCircle } from '@phosphor-icons/react'
import DialogShell from './DialogShell'
import Field from '../form/Field'
import ErrorNotice from '../feedback/ErrorNotice'
import ReservedMessage from '../feedback/ReservedMessage'
import LoadingButton from '../controls/LoadingButton'
import { extractApiError, type ApiError } from '../../api/errors'
import { getTwoFactorEnabled, requestStepUp } from '../../api/stepUp'
import { maxLength, required } from '../../lib/rules'
import { useFormValidation } from '../../hooks/useFormValidation'

interface Props {
  open: boolean
  onDone: (ok: boolean) => void
}

/** Re-authentication before a sensitive admin action: the password, plus the authenticator code when the user's TOTP is on. */
export default function StepUpDialog({ open, onDone }: Props) {
  const { t } = useTranslation('dialogs')
  const [password, setPassword] = useState('')
  const [code, setCode] = useState('')
  // null = not known yet / status call failed: the code field is then offered as optional, the server decides
  const [totp, setTotp] = useState<boolean | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)

  useEffect(() => {
    if (!open) return
    let alive = true
    getTwoFactorEnabled().then((v) => alive && setTotp(v)).catch(() => alive && setTotp(null))
    return () => {
      alive = false
    }
  }, [open])

  const showCode = totp !== false
  const form = useFormValidation(
    { password: [required()], code: totp ? [required(), maxLength(32)] : [maxLength(32)] },
    { password, code },
  )

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (busy || !form.attempt()) return
    setBusy(true)
    setError(null)
    try {
      await requestStepUp(password, showCode ? code.trim() : undefined)
      setPassword('')
      setCode('')
      onDone(true)
    } catch (err) {
      setError(extractApiError(err))
    } finally {
      setBusy(false)
    }
  }

  const clearAnswer = () => setError((e) => (e?.code === 'auth.step_up_failed' ? null : e))

  const cancel = () => {
    setPassword('')
    setCode('')
    setError(null)
    onDone(false)
  }

  // A wrong password or code is a field-level answer, everything else (lockout, rate limit, network) is shown in full.
  const fieldLevel = error?.code === 'auth.step_up_failed'

  return (
    <DialogShell
      open={open}
      onClose={cancel}
      role="alertdialog"
      size="sm"
      title={<><ShieldCheck size={20} aria-hidden /> {t('stepUp.title')}</>}
      footer={
        <>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={cancel}>{t('cancel')}</button>
          <LoadingButton type="submit" form="cl-stepup-form" className="cl-btn cl-btn-primary" loading={busy}>{t('stepUp.confirm')}</LoadingButton>
        </>
      }
    >
      <form id="cl-stepup-form" onSubmit={submit} noValidate className="cl-dialog-form">
        <p className="cl-dialog-text">{t('stepUp.text')}</p>
        <Field
          {...form.field('password')}
          label={t('stepUp.password')}
          type="password"
          autoComplete="current-password"
          revealable
          autoFocus
          value={password}
          onChange={(v) => { setPassword(v); clearAnswer() }}
          disabled={busy}
        />
        {showCode && (
          <Field
            {...form.field('code')}
            label={totp ? t('stepUp.code') : t('stepUp.codeOptional')}
            autoComplete="one-time-code"
            inputMode="text"
            value={code}
            onChange={(v) => { setCode(v); clearAnswer() }}
            disabled={busy}
            hint={t('stepUp.codeHint')}
          />
        )}
        {/* A wrong password or code is a calm one-line answer in reserved room; it vanishes on the next keystroke. */}
        <ReservedMessage lines={2} reserve={[t('stepUp.reserve')]} className="cl-field-message">
          {fieldLevel && error && (
            <span className="cl-field-message-text">
              <WarningCircle size={14} weight="fill" aria-hidden /> {error.message}
            </span>
          )}
        </ReservedMessage>
        {error && !fieldLevel && <ErrorNotice error={error} title={t('stepUp.failed')} />}
      </form>
    </DialogShell>
  )
}
