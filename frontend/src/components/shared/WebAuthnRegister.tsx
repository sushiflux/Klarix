import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { KeyRound, Fingerprint } from 'lucide-react'
import { registerWebAuthnCredential } from '../../api/webauthn'
import { isWebAuthnSupported } from '../../lib/webauthn'
import { isStepUpCancelled, useStepUp } from '../dialogs/useStepUp'
import Field from '../form/Field'
import LoadingButton from '../controls/LoadingButton'
import ErrorNotice from '../feedback/ErrorNotice'
import ReservedMessage from '../feedback/ReservedMessage'

interface Props {
  onDone: () => void
  onCancel?: () => void
}

export default function WebAuthnRegister({ onDone, onCancel }: Props) {
  const { t } = useTranslation('shared')
  const { t: tDialogs } = useTranslation('dialogs')
  const [name, setName] = useState('')
  const [loading, setLoading] = useState<'key' | 'passkey' | null>(null)
  const [error, setError] = useState<unknown>(null)
  const { run: withStepUp } = useStepUp()

  const register = async (discoverable: boolean) => {
    setError(null)
    setLoading(discoverable ? 'passkey' : 'key')
    try {
      const label = name.trim() || (discoverable ? t('webauthn.defaultPasskey') : t('webauthn.defaultKey'))
      // The server wants a fresh confirmation (password and, when active, the 2FA code); one token covers begin and complete
      await withStepUp(() => registerWebAuthnCredential(label, discoverable))
      onDone()
    } catch (err) {
      if (!isStepUpCancelled(err)) setError(err)
    } finally {
      setLoading(null)
    }
  }

  if (!isWebAuthnSupported()) {
    return <ErrorNotice error={{ code: 'client.webauthn_unsupported', message: t('webauthn.unsupported') }} title={t('webauthn.unsupportedTitle')} />
  }

  return (
    <div className="cl-tfa">
      <Field name="credentialName" label={t('webauthn.name')} value={name} onChange={(v) => { setName(v); setError(null) }}
        placeholder={t('webauthn.namePlaceholder')} autoComplete="off" maxLength={80} />
      {error != null && <ErrorNotice error={error} title={t('webauthn.failed')} />}
      {/* The browser asks for the key or the biometric itself; this line says so without moving anything */}
      <ReservedMessage reserve={[t('webauthn.waiting')]} lines={1}>
        {loading !== null && <span className="cl-msg">{t('webauthn.waiting')}</span>}
      </ReservedMessage>
      <div className="cl-form-actions">
        {onCancel && <button type="button" className="cl-btn cl-btn-ghost" onClick={onCancel}>{tDialogs('cancel')}</button>}
        <LoadingButton type="button" className="cl-btn cl-btn-ghost" loading={loading === 'key'} disabled={loading === 'passkey'} onClick={() => register(false)}>
          <KeyRound size={15} aria-hidden /> {t('webauthn.addKey')}
        </LoadingButton>
        <LoadingButton type="button" className="cl-btn cl-add-accent" loading={loading === 'passkey'} disabled={loading === 'key'} onClick={() => register(true)}>
          <Fingerprint size={15} aria-hidden /> {t('webauthn.addPasskey')}
        </LoadingButton>
      </div>
    </div>
  )
}
