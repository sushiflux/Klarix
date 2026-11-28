import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { KeyRound, Save, User, CheckCircle, ShieldCheck, Fingerprint, Trash2, Palette, LifeBuoy, Sun, Moon } from 'lucide-react'
import * as profileApi from '../api/profile'
import { getTwoFactorStatus, disableTwoFactor } from '../api/twoFactor'
import { getWebAuthnCredentials, deleteWebAuthnCredential, type WebAuthnCredentialItem } from '../api/webauthn'
import { extractApiError, isApiCode } from '../api/errors'
import { useAuth } from '../context/AuthContext'
import { useTheme } from '../context/ThemeContext'
import { useLanguage } from '../hooks/useLanguage'
import { useDesign, LEICHT_AVAILABLE, type Design } from '../components/design/designContext'
import { useIconPack } from '../context/IconPackContext'
import { ICON_PACKS, type IconPackId } from '../data/iconPacks'
import { resolveIconName } from '../utils/resolveIcon'
import { formatDate } from '../i18n/format'
import { useUrlState } from '../hooks/useUrlState'
import { useAuthRules } from '../hooks/useAuthRules'
import { useFormValidation } from '../hooks/useFormValidation'
import { displayNameRules, email as emailRule, required } from '../lib/rules'
import Modal from '../components/shared/Modal'
import TwoFactorSetup from '../components/shared/TwoFactorSetup'
import WebAuthnRegister from '../components/shared/WebAuthnRegister'
import PasswordChangeForm from '../components/account/PasswordChangeForm'
import Field from '../components/form/Field'
import Toggle from '../components/controls/Toggle'
import Segmented from '../components/controls/Segmented'
import { useScreenHints } from '../components/helper/useScreenHints'
import { useHelper } from '../components/helper/useHelper'
import type { ScreenHints } from '../components/helper/types'
import LoadingButton from '../components/controls/LoadingButton'
import ReservedMessage from '../components/feedback/ReservedMessage'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useConfirm } from '../components/dialogs/useConfirm'
import { isStepUpCancelled, useStepUp } from '../components/dialogs/useStepUp'
import { STORAGE_KEYS } from '../storage/keys'

// A small preview of three typical category icons so the difference between the packs is visible without creating a category first.
const PREVIEW_ICONS = ['home', 'shopping_cart', 'directions_car']

// Hints of this screen (live helper): each target carries data-hint="<target>" below. Texts: account:hints.<id>.title / .body
const SCREEN_HINTS: ScreenHints = {
  screen: 'account',
  steps: [
    { id: 'profile', target: 'account-profile', titleKey: 'account:hints.profile.title', bodyKey: 'account:hints.profile.body' },
    { id: 'appearance', target: 'account-appearance', titleKey: 'account:hints.appearance.title', bodyKey: 'account:hints.appearance.body' },
    { id: 'password', target: 'account-password', titleKey: 'account:hints.password.title', bodyKey: 'account:hints.password.body' },
    { id: 'twofa', target: 'account-twofa', titleKey: 'account:hints.twofa.title', bodyKey: 'account:hints.twofa.body' },
    { id: 'restart', target: 'account-helper', titleKey: 'account:hints.restart.title', bodyKey: 'account:hints.restart.body' },
    { id: 'helper', target: 'helper', titleKey: 'account:hints.helper.title', bodyKey: 'account:hints.helper.body' },
  ],
}

// "Mein Konto": the signed-in person's OWN options only. Everything that changes the instance lives under "App-Administration".
// Open dialogs live in the URL (?dialog=2fa | 2fa-replace | passkey), so F5 keeps the view. Saving never leaves the page.
export default function Profile() {
  const { t } = useTranslation('frame')
  const { t: ta } = useTranslation('account')
  const { user, setDisplayName: setAuthDisplayName } = useAuth()
  const { theme, setTheme } = useTheme()
  const { language, setLanguage } = useLanguage()
  const { design, setDesign } = useDesign()
  const helper = useHelper()
  const { setIconPack } = useIconPack()
  const confirm = useConfirm()
  const { run: withStepUp } = useStepUp()
  const authRules = useAuthRules()
  const [dialog, setDialog] = useUrlState('dialog', '')
  useScreenHints(SCREEN_HINTS)

  const [displayName, setDisplayName] = useState('')
  const [email, setEmail] = useState('')
  const [animDash, setAnimDash] = useState(true)
  // Local choice until "Speichern": like animDash the pack applies app-wide after saving; only the tile preview reacts at once
  const [iconPack, setIconPackLocal] = useState<IconPackId>('material')
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)
  const [saveError, setSaveError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})
  const [loadError, setLoadError] = useState<unknown>(null)

  const [twoFactorEnabled, setTwoFactorEnabled] = useState(false)
  const [disablePwd, setDisablePwd] = useState('')
  const [disabling, setDisabling] = useState(false)
  const [disableDone, setDisableDone] = useState(false)
  const [disableError, setDisableError] = useState<unknown>(null)
  const [disableFieldError, setDisableFieldError] = useState<string | null>(null)

  const [credentials, setCredentials] = useState<WebAuthnCredentialItem[]>([])
  const [credentialError, setCredentialError] = useState<unknown>(null)

  const profileForm = useFormValidation(
    { displayName: [required(), ...displayNameRules(authRules)], email: email ? [emailRule()] : [] },
    { displayName, email },
  )
  const disableForm = useFormValidation({ password: [required()] }, { password: disablePwd })

  const loadTwoFactorStatus = () => getTwoFactorStatus().then(s => setTwoFactorEnabled(s.enabled)).catch(() => {})
  const loadCredentials = () => getWebAuthnCredentials().then(setCredentials).catch(setCredentialError)

  useEffect(() => {
    profileApi.getProfile().then(p => {
      setDisplayName(p.displayName)
      setEmail(p.email)
      setAnimDash(p.playDashboardAnimations)
      setIconPackLocal((p.iconPack as IconPackId) || 'material')
      localStorage.setItem(STORAGE_KEYS.animDashboard, p.playDashboardAnimations ? 'true' : 'false')
    }).catch(setLoadError)
    loadTwoFactorStatus()
    loadCredentials()
  }, [user?.userId])

  const closeDialog = () => setDialog('')

  const twoFactorSetupDone = () => { closeDialog(); loadTwoFactorStatus() }
  const webAuthnRegisterDone = () => { closeDialog(); loadCredentials() }

  const removeCredential = async (c: WebAuthnCredentialItem) => {
    const ok = await confirm({
      title: t('account.passkeyRemoveTitle'),
      message: t('account.passkeyRemoveMessage', { name: c.name }),
      confirmLabel: t('account.remove'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await withStepUp(() => deleteWebAuthnCredential(c.id))
      setCredentialError(null)
      loadCredentials()
    } catch (e) {
      if (!isStepUpCancelled(e)) setCredentialError(e)
      // An already removed passkey answers 404: the reload drops it from the list
      if (isApiCode(e, 'not_found')) loadCredentials()
    }
  }

  const disableTwoFactorSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!disableForm.attempt()) return
    setDisabling(true); setDisableError(null); setDisableFieldError(null); setDisableDone(false)
    try {
      await disableTwoFactor(disablePwd)
      setDisablePwd(''); disableForm.reset(); setDisableDone(true)
      loadTwoFactorStatus()
    } catch (err) {
      const apiError = extractApiError(err)
      if (apiError.code === 'password.current_wrong') setDisableFieldError(apiError.message)
      else setDisableError(err)
    } finally {
      setDisabling(false)
    }
  }

  const saveProfile = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!profileForm.attempt()) return
    setSaving(true); setSaved(false); setSaveError(null); setServerFields({})
    try {
      const result = await profileApi.updateProfile({ displayName, email, playDashboardAnimations: animDash, iconPack })
      setAuthDisplayName(result.displayName || displayName)
      localStorage.setItem(STORAGE_KEYS.animDashboard, animDash ? 'true' : 'false')
      setIconPack(iconPack)
      setSaved(true)
    } catch (err) {
      const apiError = extractApiError(err)
      if (apiError.code === 'validation_failed' && apiError.fields && (apiError.fields.displayName || apiError.fields.email)) setServerFields(apiError.fields)
      else setSaveError(err)
    } finally {
      setSaving(false)
    }
  }

  const edited = <T,>(setter: (v: T) => void) => (v: T) => { setter(v); setSaved(false) }

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title">{t('account.title')}</h1>
          <div className="cl-page-sub">{t('account.sub')}</div>
        </div>
      </div>

      {loadError != null && <div className="cl-account-error"><ErrorNotice error={loadError} title={t('account.loadFailed')} /></div>}

      <div className="cl-account-grid">

        {/* Profile and personal preferences */}
        <div className="cl-card" data-hint="account-profile">
          <div className="cl-card-header">
            <User size={17} aria-hidden="true" /> {t('account.profile')}
          </div>
          <form onSubmit={saveProfile} className="cl-card-body" noValidate>
            <Field name="username" label={t('account.username')} value={user?.username ?? ''} onChange={() => {}} disabled />
            <Field {...profileForm.field('displayName')} label={t('account.displayName')} value={displayName} onChange={edited(setDisplayName)}
              serverError={serverFields.displayName} autoComplete="name" />
            <Field {...profileForm.field('email')} label={t('account.email')} type="email" value={email} onChange={edited(setEmail)}
              serverError={serverFields.email} autoComplete="email" />
            <div className="cl-switch-row">
              <span className="cl-switch-row-text" id="anim-label">{t('account.animations')}</span>
              <Toggle checked={animDash} onChange={edited(setAnimDash)} aria-label={t('account.animations')} />
            </div>
            <div className="cl-field">
              <label id="icon-pack-label">{t('account.iconStyle')}</label>
              <div className="cl-icon-pack-grid" role="radiogroup" aria-labelledby="icon-pack-label">
                {Object.values(ICON_PACKS).map(pack => (
                  <button
                    key={pack.id}
                    type="button"
                    role="radio"
                    aria-checked={iconPack === pack.id}
                    className={`cl-icon-pack-tile${iconPack === pack.id ? ' active' : ''}`}
                    onClick={() => { setIconPackLocal(pack.id); setSaved(false) }}
                  >
                    <div className="cl-icon-pack-tile-preview">
                      {PREVIEW_ICONS.map(ic => (
                        <span key={ic}>{pack.render(resolveIconName(ic, pack.id), { size: 20 })}</span>
                      ))}
                    </div>
                    <span className="cl-icon-pack-tile-label">{pack.label}</span>
                  </button>
                ))}
              </div>
            </div>
            {saveError != null && <ErrorNotice error={saveError} title={t('account.saveFailed')} />}
            <div className="cl-form-actions cl-form-actions--status">
              <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>
                <Save size={15} aria-hidden="true" /> {t('account.save')}
              </LoadingButton>
              <ReservedMessage reserve={[t('account.saved')]} lines={1}>
                {saved && <span className="cl-msg cl-msg-success"><CheckCircle size={14} aria-hidden="true" /> {t('account.saved')}</span>}
              </ReservedMessage>
            </div>
          </form>
        </div>

        {/* Appearance: theme, language and design are personal settings of this browser and apply at once */}
        <div className="cl-card" data-hint="account-appearance">
          <div className="cl-card-header">
            <Palette size={17} aria-hidden="true" /> {ta('appearance.title')}
          </div>
          <div className="cl-card-body">
            <div className="cl-pref-row">
              <span className="cl-pref-label">{t('user.appearance')}</span>
              <Segmented<'light' | 'dark'>
                ariaLabel={t('user.appearance')}
                value={theme === 'dark' ? 'dark' : 'light'}
                onChange={setTheme}
                options={[
                  { value: 'light', label: t('user.light'), icon: <Sun size={14} aria-hidden="true" /> },
                  { value: 'dark', label: t('user.dark'), icon: <Moon size={14} aria-hidden="true" /> },
                ]}
              />
            </div>
            <div className="cl-pref-row">
              <span className="cl-pref-label">{t('user.language')}</span>
              <Segmented<'de' | 'en'>
                ariaLabel={t('user.language')}
                value={language}
                onChange={setLanguage}
                options={[{ value: 'de', label: 'DE' }, { value: 'en', label: 'EN' }]}
              />
            </div>
            <div className="cl-pref-row">
              <span className="cl-pref-label">{ta('appearance.design')}</span>
              <Segmented<Design>
                ariaLabel={ta('appearance.design')}
                value={design}
                onChange={setDesign}
                options={[
                  { value: 'klassisch', label: ta('appearance.classic') },
                  { value: 'leicht', label: ta('appearance.light'), disabled: !LEICHT_AVAILABLE && design !== 'leicht' },
                ]}
              />
              <p className="cl-pref-hint">{LEICHT_AVAILABLE ? ta('appearance.designText') : ta('appearance.designSoon')}</p>
            </div>
          </div>
        </div>

        {/* Change password: current once, new twice */}
        <div className="cl-card" data-hint="account-password">
          <div className="cl-card-header">
            <KeyRound size={17} aria-hidden="true" /> {t('account.password')}
          </div>
          <div className="cl-card-body">
            <PasswordChangeForm />
          </div>
        </div>

        {/* Two-factor authentication */}
        <div className="cl-card" data-hint="account-twofa">
          <div className="cl-card-header">
            <ShieldCheck size={17} aria-hidden="true" /> {t('account.twofa')}
          </div>
          <div className="cl-card-body">
            {twoFactorEnabled ? (
              <>
                <p className="cl-card-text">{t('account.twofaOn')}</p>
                <form onSubmit={disableTwoFactorSubmit} noValidate>
                  <Field {...disableForm.field('password')} label={t('account.password1')} type="password" revealable value={disablePwd}
                    onChange={(v) => { setDisablePwd(v); setDisableDone(false); setDisableFieldError(null) }}
                    autoComplete="current-password" serverError={disableFieldError} />
                  {disableError != null && <ErrorNotice error={disableError} title={t('account.twofaDisableFailed')} />}
                  <div className="cl-form-actions">
                    <button type="button" className="cl-btn cl-btn-ghost" onClick={() => setDialog('2fa-replace')}>{t('account.twofaReplace')}</button>
                    <LoadingButton type="submit" className="cl-btn cl-btn-danger" loading={disabling}>{t('account.disable')}</LoadingButton>
                  </div>
                </form>
              </>
            ) : (
              <>
                <p className="cl-card-text">{t('account.twofaOff')}</p>
                {disableDone && <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('account.twofaDisabled')}</span>}
                <div>
                  <button type="button" className="cl-btn cl-add-accent" onClick={() => setDialog('2fa')}>
                    <ShieldCheck size={15} aria-hidden="true" /> {t('account.enable')}
                  </button>
                </div>
              </>
            )}
          </div>
        </div>

        {/* Security keys and passkeys */}
        <div className="cl-card">
          <div className="cl-card-header">
            <Fingerprint size={17} aria-hidden="true" /> {t('account.passkeys')}
          </div>
          <div className="cl-card-body">
            <p className="cl-card-text">{t('account.passkeysText')}</p>
            {credentialError != null && <ErrorNotice error={credentialError} title={t('account.passkeysFailed')} />}
            {credentials.length > 0 && (
              <div>
                {credentials.map(c => (
                  <div key={c.id} className="cl-credential-row">
                    <div>
                      <div className="cl-credential-name">{c.name}{c.isDiscoverable ? ' · ' + t('account.passkeyBadge') : ''}</div>
                      <div className="cl-credential-sub">
                        {t('account.created', { date: formatDate(c.createdAt) })}
                        {c.lastUsedAt ? ' · ' + t('account.lastUsed', { date: formatDate(c.lastUsedAt) }) : ''}
                      </div>
                    </div>
                    <button type="button" className="cl-icon-btn cl-icon-btn--danger cl-icon-btn--target"
                      aria-label={t('account.passkeyRemoveLabel', { name: c.name })} onClick={() => removeCredential(c)}>
                      <Trash2 size={16} aria-hidden="true" />
                    </button>
                  </div>
                ))}
              </div>
            )}
            <div>
              <button type="button" className="cl-btn cl-add-accent" onClick={() => setDialog('passkey')}>
                <Fingerprint size={15} aria-hidden="true" /> {t('account.add')}
              </button>
            </div>
          </div>
        </div>

        {/* Live helper: restart the intro and every page's hints */}
        <div className="cl-card" data-hint="account-helper">
          <div className="cl-card-header">
            <LifeBuoy size={17} aria-hidden="true" /> {ta('helper.title')}
          </div>
          <div className="cl-card-body">
            <p className="cl-card-text">{ta('helper.text')}</p>
            <div>
              <button type="button" className="cl-btn cl-btn-ghost" onClick={helper.restartAll}>
                <LifeBuoy size={15} aria-hidden="true" /> {ta('helper.restart')}
              </button>
            </div>
          </div>
        </div>

      </div>

      {dialog === '2fa' && (
        <Modal title={t('account.twofaSetupTitle')} onClose={closeDialog}>
          <TwoFactorSetup onDone={twoFactorSetupDone} onCancel={closeDialog} />
        </Modal>
      )}

      {dialog === '2fa-replace' && (
        <Modal title={t('account.twofaReplaceTitle')} onClose={closeDialog}>
          <TwoFactorSetup replacing onDone={twoFactorSetupDone} onCancel={closeDialog} />
        </Modal>
      )}

      {dialog === 'passkey' && (
        <Modal title={t('account.passkeyAddTitle')} onClose={closeDialog}>
          <WebAuthnRegister onDone={webAuthnRegisterDone} onCancel={closeDialog} />
        </Modal>
      )}
    </div>
  )
}
