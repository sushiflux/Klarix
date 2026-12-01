import { useTranslation } from 'react-i18next'
import { CheckCircle } from '@phosphor-icons/react'
import Field from '../form/Field'
import LoadingButton from '../controls/LoadingButton'
import ReservedMessage from '../feedback/ReservedMessage'
import ErrorNotice from '../feedback/ErrorNotice'
import { usePasswordChange } from './usePasswordChange'

interface Props {
  // Called after the server accepted the change. The own password change returns a new access token that is already stored.
  onDone?: () => void
  autoFocus?: boolean
  submitLabel?: string
}

// The forced password change after sign-in: current password once, new one twice (behaviour in `usePasswordChange`, also used by the
// settings page, which lays the same fields out as rows).
export default function PasswordChangeForm({ onDone, autoFocus = false, submitLabel }: Props) {
  const { t } = useTranslation('frame')
  const { form, serverFields, busy, done, error, submit, values, setters } = usePasswordChange(onDone)

  return (
    <form onSubmit={submit} noValidate className="cl-pwd-form flex flex-col gap-1">
      <Field {...form.field('current')} label={t('password.current')} type="password" value={values.current} onChange={setters.current}
        autoComplete="current-password" revealable autoFocus={autoFocus} serverError={serverFields.current} />
      <Field {...form.field('next')} label={t('password.new')} type="password" value={values.next} onChange={setters.next}
        autoComplete="new-password" revealable serverError={serverFields.next} />
      <Field {...form.field('repeat')} label={t('password.repeat')} type="password" value={values.repeat} onChange={setters.repeat}
        autoComplete="new-password" revealable />

      {error != null && <ErrorNotice error={error} title={t('password.failed')} />}

      <div className="cl-form-actions cl-form-actions--status mt-2">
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
