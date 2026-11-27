import { useNavigate } from 'react-router'
import { useTranslation } from 'react-i18next'
import { KeyRound } from 'lucide-react'
import { useAuth } from '../context/AuthContext'
import PasswordChangeForm from '../components/account/PasswordChangeForm'

// Forced password change (administrator reset or first sign-in). Same form as on the account page. This screen only exists for
// this one step, so leaving it after success is the point of the page and not a "save that moves the user".
export default function ChangePassword() {
  const { t } = useTranslation('frame')
  const { clearMustChangePassword, logout } = useAuth()
  const nav = useNavigate()

  return (
    <div className="cl-auth-page">
      <div className="cl-card cl-auth-card">
        <div className="cl-auth-head">
          <div className="cl-auth-icon"><KeyRound size={18} aria-hidden="true" /></div>
          <div>
            <h1 className="cl-auth-title">{t('password.forcedTitle')}</h1>
            <p className="cl-auth-sub">{t('password.forcedSub')}</p>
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
