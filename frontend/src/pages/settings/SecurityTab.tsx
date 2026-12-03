import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CheckCircle, Fingerprint, KeyRound, ShieldCheck, Trash2, XCircle } from 'lucide-react'
import { getTwoFactorStatus, disableTwoFactor } from '../../api/twoFactor'
import { getWebAuthnCredentials, deleteWebAuthnCredential, type WebAuthnCredentialItem } from '../../api/webauthn'
import { extractApiError, isApiCode } from '../../api/errors'
import { formatDate } from '../../i18n/format'
import { useUrlState } from '../../hooks/useUrlState'
import { useFormValidation } from '../../hooks/useFormValidation'
import { required } from '../../lib/rules'
import Modal from '../../components/shared/Modal'
import TwoFactorSetup from '../../components/shared/TwoFactorSetup'
import WebAuthnRegister from '../../components/shared/WebAuthnRegister'
import { usePasswordChange } from '../../components/account/usePasswordChange'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { useConfirm } from '../../components/dialogs/useConfirm'
import { isStepUpCancelled, useStepUp } from '../../components/dialogs/useStepUp'
import { useAuth } from '../../context/AuthContext'
import { useEdition } from '../../desktop/editionState'
import { readSecurityShape, writeSecurityShape } from './securityShape'
import { passkeySectionView } from './passkeySection'
import SettingsSection, { SettingsFooter, SettingsNotice, SettingsRow } from '../../components/settings/SettingsSection'

// Invisible stand-in for the remove button of a passkey row (gives the hint row a passkey row's height).
const rowSlot = <span aria-hidden="true" className="cl-icon-btn cl-icon-btn--danger cl-icon-btn--target cl-set-push ml-auto invisible" />

// Tab "Sicherheit": password, two-factor authentication, security keys and passkeys. Open dialogs live in the URL
// (?tab=security&dialog=2fa | 2fa-replace | passkey), so F5 keeps the view. Nothing here leaves the tab.
export default function SecurityTab() {
  const { t } = useTranslation('frame')
  const { t: ta } = useTranslation('account')
  const confirm = useConfirm()
  const { run: withStepUp } = useStepUp()
  const [dialog, setDialog] = useUrlState('dialog', '')

  const pwd = usePasswordChange()
  const { user } = useAuth()
  // The Windows program cannot add or use passkeys (enrolment answers 404 there), but stored ones block turning the authenticator app off:
  // it loads the list and shows the section for removal only (see passkeySection.ts), without the add button and dialog
  const { passkeys: passkeysAvailable } = useEdition()
  // Last known shape of this tab (see securityShape.ts): decides which invisible stand-ins are laid out while the answers load
  const [shape] = useState(() => readSecurityShape(user?.userId))
  const [statusFailed, setStatusFailed] = useState(false)

  const [twoFactorEnabled, setTwoFactorEnabled] = useState<boolean | null>(null)
  const [disablePwd, setDisablePwd] = useState('')
  const [disabling, setDisabling] = useState(false)
  const [disableDone, setDisableDone] = useState(false)
  const [disableError, setDisableError] = useState<unknown>(null)
  const [disableFieldError, setDisableFieldError] = useState<string | null>(null)
  const disableForm = useFormValidation({ password: [required()] }, { password: disablePwd })

  const [credentials, setCredentials] = useState<WebAuthnCredentialItem[] | null>(null)
  const [credentialError, setCredentialError] = useState<unknown>(null)

  const loadTwoFactorStatus = () => getTwoFactorStatus().then(s => setTwoFactorEnabled(s.enabled)).catch(() => setStatusFailed(true))
  const loadCredentials = () => getWebAuthnCredentials().then(setCredentials).catch(setCredentialError)

  useEffect(() => {
    let alive = true
    getTwoFactorStatus().then(s => { if (alive) setTwoFactorEnabled(s.enabled) }).catch(() => { if (alive) setStatusFailed(true) })
    getWebAuthnCredentials().then(c => { if (alive) setCredentials(c) }).catch(e => { if (alive) setCredentialError(e) })
    return () => { alive = false }
  }, [])

  // Remember the answers for the next visit
  useEffect(() => { if (twoFactorEnabled !== null) writeSecurityShape(user?.userId, { twofa: twoFactorEnabled }) }, [twoFactorEnabled, user?.userId])
  useEffect(() => { if (credentials !== null) writeSecurityShape(user?.userId, { passkeys: credentials.length > 0 }) }, [credentials, user?.userId])

  // Layout while loading: the remembered shape, or "off". Without a remembered shape the passkey section (the last block, nothing below it)
  // waits until both answers are in, and the two-factor card until its own answer is in, so a first visit never shows a stand-in that turns
  // out wrong and moves something (a block that is not there yet moves nothing).
  const twoFactorLoading = twoFactorEnabled === null
  const shownTwoFactor = twoFactorEnabled ?? shape.twofa ?? false
  const showTwoFactor = !twoFactorLoading || statusFailed || shape.twofa !== undefined
  const passkeyView = passkeySectionView({
    passkeysAvailable,
    twoFactorAnswered: !twoFactorLoading || statusFailed,
    count: credentials?.length ?? null,
    loadFailed: credentialError != null,
    shape,
  })
  const showPasskeys = passkeyView !== 'hidden'
  const canAddPasskey = passkeyView === 'full'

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
      // A refusal to turn the authenticator app off because of this passkey is out of date once the passkey is gone
      setDisableError(null)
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

  return (
    <>
      {/* Change password: current once, new twice */}
      <SettingsSection
        icon={<KeyRound size={17} aria-hidden="true" />}
        title={t('account.password')}
        hint="account-password"
        onSubmit={pwd.submit}
        footer={
          <SettingsFooter saved={{ show: pwd.done, text: t('password.saved') }}>
            <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={pwd.busy}>{t('password.submit')}</LoadingButton>
          </SettingsFooter>
        }
      >
        <SettingsRow fields label={t('password.current')} description={ta('settings.password.currentDesc')}>
          <Field {...pwd.form.field('current')} label={t('password.current')} type="password" value={pwd.values.current} onChange={pwd.setters.current}
            autoComplete="current-password" revealable serverError={pwd.serverFields.current} className="cl-set-field relative w-full max-w-[420px]" />
        </SettingsRow>
        <SettingsRow fields label={t('password.new')} description={ta('settings.password.newDesc')}>
          <Field {...pwd.form.field('next')} label={t('password.new')} type="password" value={pwd.values.next} onChange={pwd.setters.next}
            autoComplete="new-password" revealable serverError={pwd.serverFields.next} className="cl-set-field relative w-full max-w-[420px]" />
        </SettingsRow>
        <SettingsRow fields label={t('password.repeat')} description={ta('settings.password.repeatDesc')}>
          <Field {...pwd.form.field('repeat')} label={t('password.repeat')} type="password" value={pwd.values.repeat} onChange={pwd.setters.repeat}
            autoComplete="new-password" revealable className="cl-set-field relative w-full max-w-[420px]" />
        </SettingsRow>
        {pwd.error != null && <SettingsNotice><ErrorNotice error={pwd.error} title={t('password.failed')} /></SettingsNotice>}
      </SettingsSection>

      {/* Two-factor authentication: status, replace the app, deactivate with the password, or set up when off */}
      {showTwoFactor && <SettingsSection
        icon={<ShieldCheck size={17} aria-hidden="true" />}
        title={t('account.twofa')}
        hint="account-twofa"
        onSubmit={shownTwoFactor && !twoFactorLoading ? disableTwoFactorSubmit : e => e.preventDefault()}
        // While the status loads, the footer of the remembered state is laid out invisibly, so nothing moves when it arrives
        footer={twoFactorLoading ? (
          shownTwoFactor ? (
            <SettingsFooter>
              <button type="button" tabIndex={-1} aria-hidden="true" className="cl-btn cl-btn-danger invisible">{t('account.disable')}</button>
            </SettingsFooter>
          ) : (
            <SettingsFooter saved={{ show: false, text: t('account.twofaDisabled') }}>
              <button type="button" tabIndex={-1} aria-hidden="true" className="cl-btn cl-add-accent invisible"><ShieldCheck size={15} aria-hidden="true" /> {t('account.enable')}</button>
            </SettingsFooter>
          )
        ) : twoFactorEnabled ? (
          <SettingsFooter>
            <LoadingButton type="submit" className="cl-btn cl-btn-danger" loading={disabling}>{t('account.disable')}</LoadingButton>
          </SettingsFooter>
        ) : (
          <SettingsFooter saved={{ show: disableDone, text: t('account.twofaDisabled') }}>
            <button type="button" className="cl-btn cl-add-accent" onClick={() => setDialog('2fa')}>
              <ShieldCheck size={15} aria-hidden="true" /> {t('account.enable')}
            </button>
          </SettingsFooter>
        )}
      >
        <SettingsRow label={ta('settings.twofa.status')} description={shownTwoFactor ? ta('settings.twofa.statusOn') : ta('settings.twofa.statusOff')}>
          {/* While the status loads, an invisible chip of the remembered state holds its room */}
          {shownTwoFactor
            ? <span aria-hidden={twoFactorLoading || undefined} className={`cl-set-chip cl-set-chip--on inline-flex items-center gap-[0.4rem] rounded-badge p-[0.2rem_0.625rem] text-[0.78rem] text-income [background:var(--c-income-bg)] [border:1px_solid_var(--c-income-bd)] [font-weight:600]${twoFactorLoading ? ' invisible' : ''}`}><CheckCircle size={14} aria-hidden="true" /> {ta('settings.twofa.chipOn')}</span>
            : <span aria-hidden={twoFactorLoading || undefined} className={`cl-set-chip inline-flex items-center gap-[0.4rem] rounded-badge p-[0.2rem_0.625rem] text-[0.78rem] text-text-2 [background:var(--c-surface-2)] [border:1px_solid_var(--c-border)] [font-weight:600]${twoFactorLoading ? ' invisible' : ''}`}><XCircle size={14} aria-hidden="true" /> {ta('settings.twofa.chipOff')}</span>}
        </SettingsRow>
        {shownTwoFactor && (
          <>
            <SettingsRow ghost={twoFactorLoading} label={ta('settings.twofa.app')} description={ta('settings.twofa.appDesc')}>
              <button type="button" className="cl-btn cl-btn-ghost" aria-label={t('account.twofaReplace')} onClick={() => setDialog('2fa-replace')}>{ta('settings.twofa.replace')}</button>
            </SettingsRow>
            <SettingsRow ghost={twoFactorLoading} fields label={t('account.password1')} description={ta('settings.twofa.passwordDesc')}>
              <Field {...disableForm.field('password')} label={t('account.password1')} type="password" revealable value={disablePwd}
                onChange={v => { setDisablePwd(v); setDisableDone(false); setDisableFieldError(null) }}
                autoComplete="current-password" serverError={disableFieldError} className="cl-set-field relative w-full max-w-[420px]" />
            </SettingsRow>
          </>
        )}
        {disableError != null && <SettingsNotice><ErrorNotice error={disableError} title={t('account.twofaDisableFailed')} /></SettingsNotice>}
      </SettingsSection>}

      {/* Security keys and passkeys */}
      {showPasskeys && <SettingsSection
        icon={<Fingerprint size={17} aria-hidden="true" />}
        title={t('account.passkeys')}
        note={canAddPasskey ? t('account.passkeysText') : t('account.passkeysDesktopText')}
        hint="account-passkeys"
        footer={canAddPasskey ? (
          <SettingsFooter>
            <button type="button" className="cl-btn cl-add-accent" onClick={() => setDialog('passkey')}>
              <Fingerprint size={15} aria-hidden="true" /> {t('account.add')}
            </button>
          </SettingsFooter>
        ) : undefined}
      >
        {/* While the list loads, an invisible row of the remembered kind holds the room of the first row (rigid layout): built like a real
            passkey row (name, one-line description, tag, remove button) when the user had passkeys, else like the hint row. The hint row
            carries the same invisible remove-button slot, so a row has the same height whether it is a hint or a passkey. */}
        {credentials === null && credentialError == null && (shape.passkeys
          ? (
            <SettingsRow ghost compact label={ta('settings.passkeys.emptyTitle')} description={t('account.created', { date: formatDate('2026-01-01T00:00:00Z') })}>
              <span className="cl-set-tag inline-flex items-center rounded-badge p-[0.15rem_0.5rem] text-[0.75rem] whitespace-nowrap [border:1px_solid_transparent] [font-weight:600]">{t('account.passkeyBadge')}</span>
              {rowSlot}
            </SettingsRow>
          )
          : <SettingsRow ghost compact label={ta('settings.passkeys.emptyTitle')} description={ta('settings.passkeys.emptyDesc')}>{rowSlot}</SettingsRow>)}
        {credentials !== null && credentials.length === 0 && (
          <SettingsRow compact label={ta('settings.passkeys.emptyTitle')} description={ta('settings.passkeys.emptyDesc')}>{rowSlot}</SettingsRow>
        )}
        {credentials?.map(c => (
          <SettingsRow
            key={c.id}
            compact
            label={c.name}
            description={t('account.created', { date: formatDate(c.createdAt) }) + (c.lastUsedAt ? ' · ' + t('account.lastUsed', { date: formatDate(c.lastUsedAt) }) : '')}
          >
            <span className="cl-set-tag inline-flex items-center rounded-badge p-[0.15rem_0.5rem] text-[0.75rem] whitespace-nowrap text-text-2 [background:var(--c-surface-2)] [border:1px_solid_var(--c-border)] [font-weight:600]">{c.isDiscoverable ? t('account.passkeyBadge') : ta('settings.passkeys.securityKeyBadge')}</span>
            <button type="button" className="cl-icon-btn cl-icon-btn--danger cl-icon-btn--target cl-set-push ml-auto"
              aria-label={t('account.passkeyRemoveLabel', { name: c.name })} onClick={() => removeCredential(c)}>
              <Trash2 size={16} aria-hidden="true" />
            </button>
          </SettingsRow>
        ))}
        {credentialError != null && <SettingsNotice><ErrorNotice error={credentialError} title={t('account.passkeysFailed')} /></SettingsNotice>}
      </SettingsSection>}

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
      {dialog === 'passkey' && passkeysAvailable && (
        <Modal title={t('account.passkeyAddTitle')} onClose={closeDialog}>
          <WebAuthnRegister onDone={webAuthnRegisterDone} onCancel={closeDialog} />
        </Modal>
      )}
    </>
  )
}
