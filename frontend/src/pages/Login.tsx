import { type FormEvent, useEffect, useState } from 'react'
import { useNavigate } from 'react-router'
import { useTranslation } from 'react-i18next'
import { LayoutDashboard, Landmark, PiggyBank, Tags, ShieldCheck, Info } from 'lucide-react'
import { useAuth } from '../context/AuthContext'
import { getSetupState, type SetupState } from '../api/auth'
import { takeSessionNotice } from '../api/client'
import { extractApiError } from '../api/errors'
import { useFormValidation } from '../hooks/useFormValidation'
import { useAuthRules } from '../hooks/useAuthRules'
import { useLanguage } from '../hooks/useLanguage'
import { passwordRules, usernameRules, required, sameAs, oneTimeCode } from '../lib/rules'
import Field from '../components/form/Field'
import LoadingButton from '../components/controls/LoadingButton'
import Segmented from '../components/controls/Segmented'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { LogoMark, Wordmark } from '../components/brand/Logo'
import VersionLabel from '../components/brand/VersionLabel'
import { APP_NAME } from '../constants'
import { STORAGE_KEYS } from '../storage/keys'

interface RedirectableUser {
  isAdmin: boolean
  mustChangePassword: boolean
  mustSetup2FA: boolean
  showCountdown: boolean
}

// Where the user wanted to go before the session ended (stored by the api client); only same-origin paths count.
function takeReturnTo(): string | null {
  try {
    const v = sessionStorage.getItem(STORAGE_KEYS.returnTo)
    sessionStorage.removeItem(STORAGE_KEYS.returnTo)
    if (v && v.startsWith('/') && !v.startsWith('//') && !v.startsWith('/login')) return v
  } catch { /* storage refused */ }
  return null
}

const FEATURES = [
  { key: 'dashboard', icon: LayoutDashboard },
  { key: 'bank', icon: Landmark },
  { key: 'goals', icon: PiggyBank },
  { key: 'categories', icon: Tags },
  { key: 'selfhosted', icon: ShieldCheck },
] as const

type Mode = 'login' | 'setup' | 'twofactor'

export default function Login() {
  const { t } = useTranslation('frame')
  const { login, setup, completeTwoFactorLogin, completeWebAuthnLogin, loginWithPasskey } = useAuth()
  const { language, setLanguage } = useLanguage()
  const authRules = useAuthRules()
  const nav = useNavigate()

  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [twoFactorToken, setTwoFactorToken] = useState<string | null>(null)
  const [twoFactorMethods, setTwoFactorMethods] = useState<('totp' | 'webauthn')[]>([])
  const [code, setCode] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [loading, setLoading] = useState(false)
  const [webAuthnBusy, setWebAuthnBusy] = useState(false)

  const [setupState, setSetupState] = useState<SetupState | null>(null)
  const [setupFailed, setSetupFailed] = useState<unknown>(null)
  const [setupPasswordRepeat, setSetupPasswordRepeat] = useState('')
  const [setupCode, setSetupCode] = useState('')
  const [setupCodeError, setSetupCodeError] = useState<string | null>(null)

  // Notice left by the api client when the session ended (revoked, reuse of a refresh token, ...): read once, shown until sign-in
  const [notice] = useState(() => takeSessionNotice())

  useEffect(() => { getSetupState().then(setSetupState).catch((e) => { setSetupFailed(e); setSetupState({ required: false }) }) }, [])

  const mode: Mode = twoFactorToken ? 'twofactor' : setupState?.required ? 'setup' : 'login'

  // Live validation for the first-run form (the sign-in form itself is not validated on purpose)
  const setupForm = useFormValidation(
    {
      username: usernameRules(authRules),
      password: passwordRules(authRules),
      repeat: [required(), sameAs(() => password)],
      setupCode: [required()],
    },
    { username, password, repeat: setupPasswordRepeat, setupCode },
  )
  const codeForm = useFormValidation({ code: [required(), oneTimeCode(6)] }, { code })

  const redirectAfterLogin = (u: RedirectableUser) => {
    if (u.mustChangePassword) nav('/change-password', { replace: true })
    else if (u.mustSetup2FA) nav('/setup-2fa', { replace: true })
    else if (u.showCountdown) nav('/countdown', { replace: true })
    else nav(takeReturnTo() ?? '/', { replace: true })
  }

  const fail = (err: unknown) => setError(err)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setError(null)
    setLoading(true)
    try {
      const result = await login(username, password)
      if ('twoFactorRequired' in result) {
        setTwoFactorToken(result.twoFactorToken)
        setTwoFactorMethods(result.methods)
      } else {
        redirectAfterLogin(result)
      }
    } catch (err) { fail(err) } finally { setLoading(false) }
  }

  const submitSetup = async (e: FormEvent) => {
    e.preventDefault()
    setError(null); setSetupCodeError(null)
    if (!setupForm.attempt()) return
    setLoading(true)
    try {
      // The server creates the account and signs it in; the context stores the answer like a normal sign-in, so no page reload is needed
      redirectAfterLogin(await setup(username, password, username, setupCode))
    } catch (err) {
      const apiError = extractApiError(err)
      if (apiError.code === 'setup.code_invalid') setSetupCodeError(apiError.message)
      else if (apiError.code === 'setup.already_done') setSetupState({ required: false })
      else fail(err)
    } finally { setLoading(false) }
  }

  const submitTwoFactor = async (e: FormEvent) => {
    e.preventDefault()
    if (!twoFactorToken || !codeForm.attempt()) return
    setError(null)
    setLoading(true)
    try {
      redirectAfterLogin(await completeTwoFactorLogin(twoFactorToken, code.replace(/\s/g, '')))
    } catch (err) {
      const apiError = extractApiError(err)
      // Session of the second step ran out: back to the password step
      if (apiError.code === 'auth.two_factor_session_expired') { setTwoFactorToken(null); setCode('') }
      fail(err)
    } finally { setLoading(false) }
  }

  const doWebAuthnLogin = async () => {
    if (!twoFactorToken) return
    setError(null)
    setWebAuthnBusy(true)
    try { redirectAfterLogin(await completeWebAuthnLogin(twoFactorToken)) } catch (err) { fail(err) } finally { setWebAuthnBusy(false) }
  }

  const doPasskeyLogin = async () => {
    setError(null)
    setWebAuthnBusy(true)
    try { redirectAfterLogin(await loginWithPasskey()) } catch (err) { fail(err) } finally { setWebAuthnBusy(false) }
  }

  const errorBlock = error != null && (
    <ErrorNotice className="cl-login-error" error={error} title={mode === 'setup' ? t('login.setupFailed') : mode === 'twofactor' ? t('login.codeFailed') : t('login.failed')} />
  )

  return (
    <div className="cl-login">
      <div className="cl-login-brand">
        <div className="cl-login-brand-top">
          <div className="cl-login-brand-logo">
            <LogoMark tone="white" size={72} className="cl-login-logo-mark" />
            <Wordmark tone="white" width={200} className="cl-login-logo-text" />
          </div>
          <h1 className="cl-login-app-name">{t('login.tagline1')}<br />{t('login.tagline2')}</h1>
          <p className="cl-login-tagline">{t('login.taglineText')}</p>
          <ul className="cl-login-cards">
            {FEATURES.map(({ key, icon: Icon }) => (
              <li className="cl-login-card" key={key}>
                <Icon size={22} aria-hidden="true" />
                <div>
                  <div className="cl-login-card-title">{t(`login.cards.${key}.title`)}</div>
                  <div className="cl-login-card-sub">{t(`login.cards.${key}.text`)}</div>
                </div>
              </li>
            ))}
          </ul>
        </div>
        {/* Below the panel only the running version with its channel symbol: no credit line, no copyright */}
        <div className="cl-login-brand-footer"><VersionLabel /></div>
      </div>

      <div className="cl-login-form-panel">
        <div className="cl-login-lang">
          <Segmented ariaLabel={t('user.language')} size="sm" value={language} onChange={(v: string) => setLanguage(v === 'de' ? 'de' : 'en')}
            options={[{ value: 'de', label: 'DE' }, { value: 'en', label: 'EN' }]} />
        </div>

        <div className="cl-login-box">
          {setupState === null ? null : mode === 'setup' ? (
            <>
              <h2>{t('login.setupTitle', { app: APP_NAME })}</h2>
              <p className="cl-login-desc">{t('login.setupDesc')}</p>

              <form onSubmit={submitSetup} noValidate>
                <Field {...setupForm.field('username')} label={t('login.username')} value={username} onChange={setUsername}
                  autoComplete="username" autoFocus />
                <Field {...setupForm.field('password')} label={t('login.password')} type="password" revealable value={password}
                  onChange={setPassword} autoComplete="new-password" />
                <Field {...setupForm.field('repeat')} label={t('login.passwordRepeat')} type="password" revealable value={setupPasswordRepeat}
                  onChange={setSetupPasswordRepeat} autoComplete="new-password" />
                <Field {...setupForm.field('setupCode')} label={t('login.setupCode')} value={setupCode} onChange={setSetupCode}
                  autoComplete="off" serverError={setupCodeError}
                  hint={t('login.setupCodeHint', { file: setupState.codeFile ?? 'setup-code.txt' })} />
                <LoadingButton type="submit" className="cl-btn cl-btn-primary cl-submit" loading={loading}>{t('login.setupSubmit')}</LoadingButton>
              </form>
              {errorBlock}
              {setupFailed != null && <ErrorNotice error={setupFailed} title={t('login.setupStateFailed')} />}
            </>
          ) : mode === 'twofactor' ? (
            <>
              <h2>{t('login.codeTitle')}</h2>
              <p className="cl-login-desc">{t('login.codeDesc')}</p>

              <form onSubmit={submitTwoFactor} noValidate>
                <Field {...codeForm.field('code')} label={t('login.code')} value={code} onChange={setCode}
                  inputMode="numeric" autoComplete="one-time-code" autoFocus placeholder="123456" />
                <LoadingButton type="submit" className="cl-btn cl-btn-primary cl-submit" loading={loading} disabled={webAuthnBusy}>{t('login.confirm')}</LoadingButton>
                {twoFactorMethods.includes('webauthn') && (
                  <LoadingButton type="button" className="cl-btn cl-btn-ghost cl-login-secondary" loading={webAuthnBusy} onClick={doWebAuthnLogin}>
                    {t('login.useKey')}
                  </LoadingButton>
                )}
                <button type="button" className="cl-btn cl-btn-ghost cl-login-secondary"
                  onClick={() => { setTwoFactorToken(null); setCode(''); setError(null) }}>
                  {t('login.back')}
                </button>
              </form>
              {errorBlock}
            </>
          ) : (
            <>
              <h2>{t('login.title')}</h2>
              <p className="cl-login-desc">{t('login.desc')}</p>

              {notice && (
                <div className="cl-login-notice" role="status">
                  <Info size={16} aria-hidden="true" />
                  <span>{notice.message}</span>
                </div>
              )}

              <form onSubmit={submit}>
                <Field name="username" label={t('login.username')} value={username} onChange={setUsername}
                  autoComplete="username webauthn" autoFocus />
                <Field name="password" label={t('login.password')} type="password" revealable value={password} onChange={setPassword}
                  autoComplete="current-password" />
                <LoadingButton type="submit" className="cl-btn cl-btn-primary cl-submit" loading={loading} disabled={webAuthnBusy || !username || !password}>
                  {t('login.submit')}
                </LoadingButton>
                <LoadingButton type="button" className="cl-btn cl-btn-ghost cl-login-secondary" loading={webAuthnBusy} onClick={doPasskeyLogin}>
                  {t('login.passkey')}
                </LoadingButton>
              </form>
              {errorBlock}
              {setupFailed != null && <ErrorNotice error={setupFailed} title={t('login.setupStateFailed')} />}
            </>
          )}
        </div>

        <div className="cl-login-form-footer"><VersionLabel /></div>
      </div>
    </div>
  )
}
