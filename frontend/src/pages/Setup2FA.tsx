import { useNavigate } from 'react-router'
import { useTranslation } from 'react-i18next'
import { ShieldCheck, KeyRound, Fingerprint } from 'lucide-react'
import { useAuth } from '../context/AuthContext'
import DesktopFrameStrip from '../desktop/DesktopFrameStrip'
import { useUrlState } from '../hooks/useUrlState'
import Segmented from '../components/controls/Segmented'
import TwoFactorSetup from '../components/shared/TwoFactorSetup'
import WebAuthnRegister from '../components/shared/WebAuthnRegister'
import { useEdition } from '../desktop/editionState'
import { effectiveTwoFactorMethod, twoFactorMethods, type TwoFactorMethod as Method } from './twoFactorMethods'

// Forced two-factor setup (an administrator requires 2FA and the account has none). The chosen method lives in the URL, so F5 keeps it.
export default function Setup2FA() {
  const { t } = useTranslation('frame')
  const { clearMustSetup2FA, logout } = useAuth()
  const nav = useNavigate()
  const [methodParam, setMethod] = useUrlState('method', 'totp')
  const { passkeys } = useEdition()
  const method = effectiveTwoFactorMethod(methodParam, passkeys)

  const done = () => {
    clearMustSetup2FA()
    nav('/', { replace: true })
  }

  return (
    <div className="cl-auth-page flex items-start justify-center p-[max(calc(var(--app-h)*0.08),var(--desktop-strip-h,0px))_1rem_2rem] [background:var(--c-bg)]">
      <DesktopFrameStrip />
      <div className="cl-card cl-auth-card w-full max-w-[460px] p-8">
        <div className="cl-auth-head mb-6 flex items-center gap-3">
          <div className="cl-auth-icon flex h-[40px] w-[40px] shrink-0 items-center justify-center rounded-md text-on-primary [background:var(--c-primary)]"><ShieldCheck size={18} aria-hidden="true" /></div>
          <div>
            <h1 className="cl-auth-title text-xl text-heading [font-weight:600] [line-height:1.3]">{t('twofa.forcedTitle')}</h1>
            <p className="cl-auth-sub m-[0.1rem_0_0] text-sm text-text-2">{t('twofa.forcedSub')}</p>
          </div>
        </div>

        {twoFactorMethods(passkeys).length > 1 && (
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
        )}
        <div className={`cl-auth-method ${passkeys ? 'mt-5' : ''}`}>
          {method === 'totp' ? <TwoFactorSetup forced onDone={done} /> : <WebAuthnRegister onDone={done} />}
        </div>
        <button type="button" className="cl-btn cl-btn-ghost cl-auth-secondary" onClick={() => { void logout() }}>
          {t('password.signOut')}
        </button>
      </div>
    </div>
  )
}
