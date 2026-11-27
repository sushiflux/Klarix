import { useNavigate } from 'react-router'
import { useTranslation } from 'react-i18next'
import { ShieldCheck, KeyRound, Fingerprint } from 'lucide-react'
import { useAuth } from '../context/AuthContext'
import { useUrlState } from '../hooks/useUrlState'
import Segmented from '../components/controls/Segmented'
import TwoFactorSetup from '../components/shared/TwoFactorSetup'
import WebAuthnRegister from '../components/shared/WebAuthnRegister'

type Method = 'totp' | 'webauthn'

// Forced two-factor setup (an administrator requires 2FA and the account has none). The chosen method lives in the URL, so F5 keeps it.
export default function Setup2FA() {
  const { t } = useTranslation('frame')
  const { clearMustSetup2FA, logout } = useAuth()
  const nav = useNavigate()
  const [methodParam, setMethod] = useUrlState('method', 'totp')
  const method: Method = methodParam === 'webauthn' ? 'webauthn' : 'totp'

  const done = () => {
    clearMustSetup2FA()
    nav('/', { replace: true })
  }

  return (
    <div className="cl-auth-page">
      <div className="cl-card cl-auth-card">
        <div className="cl-auth-head">
          <div className="cl-auth-icon"><ShieldCheck size={18} aria-hidden="true" /></div>
          <div>
            <h1 className="cl-auth-title">{t('twofa.forcedTitle')}</h1>
            <p className="cl-auth-sub">{t('twofa.forcedSub')}</p>
          </div>
        </div>

        <Segmented<Method>
          ariaLabel={t('twofa.method')}
          fullWidth
          value={method}
          onChange={setMethod}
          options={[
            { value: 'totp', label: t('twofa.totp'), icon: <KeyRound size={14} /> },
            { value: 'webauthn', label: t('twofa.key'), icon: <Fingerprint size={14} /> },
          ]}
        />
        <div className="cl-auth-method">
          {method === 'totp' ? <TwoFactorSetup forced onDone={done} /> : <WebAuthnRegister onDone={done} />}
        </div>
        <button type="button" className="cl-btn cl-btn-ghost cl-auth-secondary" onClick={() => { void logout() }}>
          {t('password.signOut')}
        </button>
      </div>
    </div>
  )
}
