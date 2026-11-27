import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CheckCircle } from '@phosphor-icons/react'
import Field from '../form/Field'
import LoadingButton from '../controls/LoadingButton'
import ReservedMessage from '../feedback/ReservedMessage'
import ErrorNotice from '../feedback/ErrorNotice'
import { useFormValidation } from '../../hooks/useFormValidation'
import { useAuthRules } from '../../hooks/useAuthRules'
import { passwordRules, required, sameAs } from '../../lib/rules'
import { extractApiError } from '../../api/errors'
import { changePassword } from '../../api/profile'

interface Props {
  // Called after the server accepted the change. The own password change returns a new access token that is already stored.
  onDone?: () => void
  autoFocus?: boolean
  submitLabel?: string
}

// The one own-password form (account page and forced change after sign-in): current password once, new one twice. Rules come from
// GET /api/auth/rules, checked on every keystroke; the server checks everything again and answers with specific errors that
// land at the matching field and vanish when that field is edited.
export default function PasswordChangeForm({ onDone, autoFocus = false, submitLabel }: Props) {
  const { t } = useTranslation('frame')
  const authRules = useAuthRules()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [repeat, setRepeat] = useState('')
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)
  const [serverFields, setServerFields] = useState<{ current?: string; next?: string }>({})
  const [error, setError] = useState<unknown>(null)

  const form = useFormValidation(
    { current: [required()], next: passwordRules(authRules), repeat: [required(), sameAs(() => next)] },
    { current, next, repeat },
  )

  const edit = (setter: (v: string) => void) => (v: string) => { setter(v); setDone(false); setError(null) }

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (busy || !form.attempt()) return
    setBusy(true); setError(null); setDone(false); setServerFields({})
    try {
      await changePassword({ currentPassword: current, newPassword: next })
      setCurrent(''); setNext(''); setRepeat(''); form.reset()
      setDone(true)
      onDone?.()
    } catch (err) {
      const apiError = extractApiError(err)
      if (apiError.code === 'password.current_wrong') setServerFields({ current: apiError.message })
      else if (apiError.code === 'password.policy') setServerFields({ next: apiError.message })
      else if (apiError.code === 'validation_failed' && apiError.fields) {
        setServerFields({ current: apiError.fields.currentPassword, next: apiError.fields.newPassword })
        if (!apiError.fields.currentPassword && !apiError.fields.newPassword) setError(err)
      } else setError(err)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate className="cl-pwd-form">
      <Field {...form.field('current')} label={t('password.current')} type="password" value={current} onChange={edit(setCurrent)}
        autoComplete="current-password" revealable autoFocus={autoFocus} serverError={serverFields.current} />
      <Field {...form.field('next')} label={t('password.new')} type="password" value={next} onChange={edit(setNext)}
        autoComplete="new-password" revealable serverError={serverFields.next} />
      <Field {...form.field('repeat')} label={t('password.repeat')} type="password" value={repeat} onChange={edit(setRepeat)}
        autoComplete="new-password" revealable />

      {error != null && <ErrorNotice error={error} title={t('password.failed')} />}

      <div className="cl-form-actions cl-form-actions--status">
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={busy}>
          {submitLabel ?? t('password.submit')}
        </LoadingButton>
        <ReservedMessage reserve={[t('password.saved')]} lines={1}>
          {done && (
            <span className="cl-msg cl-msg-success">
              <CheckCircle size={14} weight="fill" aria-hidden="true" /> {t('password.saved')}
            </span>
          )}
        </ReservedMessage>
      </div>
    </form>
  )
}
