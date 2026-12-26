import { useNavigate } from 'react-router'
import { useTranslation } from 'react-i18next'
import { KeyRound } from 'lucide-react'
import { useAuth } from '../context/AuthContext'
import DesktopFrameStrip from '../desktop/DesktopFrameStrip'
import PasswordChangeForm from '../components/account/PasswordChangeForm'

// Forced password change (administrator reset or first sign-in). Same form as on the account page. This screen only exists for
// this one step, so leaving it after success is the point of the page and not a "save that moves the user".
export default function ChangePassword() {
  const { t } = useTranslation('frame')
  const { clearMustChangePassword, logout } = useAuth()
  const nav = useNavigate()

  return (
    <div className="cl-auth-page flex items-start justify-center p-[max(calc(var(--app-h)*0.08),var(--desktop-strip-h,0px))_1rem_2rem] [background:var(--c-bg)]">
      <DesktopFrameStrip />
      <div className="cl-card cl-auth-card w-full max-w-[460px] p-8">
        <div className="cl-auth-head mb-6 flex items-center gap-3">
          <div className="cl-auth-icon flex h-[40px] w-[40px] shrink-0 items-center justify-center rounded-md text-on-primary [background:var(--c-primary)]"><KeyRound size={18} aria-hidden="true" /></div>
          <div>
            <h1 className="cl-auth-title text-xl text-heading [font-weight:600] [line-height:1.3]">{t('password.forcedTitle')}</h1>
            <p className="cl-auth-sub m-[0.1rem_0_0] text-sm text-text-2">{t('password.forcedSub')}</p>
          </div>
        </div>
        <PasswordChangeForm
          autoFocus
          submitLabel={t('password.forcedSubmit')}
          onDone={() => { clearMustChangePassword(); nav('/', { replace: true }) }}
        />
        <button type="button" className="cl-btn cl-btn-ghost cl-auth-secondary" onClick={() => { void logout() }}>
          {t('password.signOut')}
        </button>
      </div>
    </div>
  )
}
