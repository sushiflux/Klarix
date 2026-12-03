import { useTranslation } from 'react-i18next'
import { Save, User } from 'lucide-react'
import { useAuth } from '../../context/AuthContext'
import { useAuthRules } from '../../hooks/useAuthRules'
import { useFormValidation } from '../../hooks/useFormValidation'
import { displayNameRules, email as emailRule, required } from '../../lib/rules'
import Field from '../../components/form/Field'
import { saveEnabled } from '../../components/form/loadGate'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import SettingsSection, { SettingsFooter, SettingsNotice, SettingsRow } from '../../components/settings/SettingsSection'
import type { ProfileSettings } from './useProfileSettings'

// Tab "Profil": the person's name and e-mail with their own save. Saving stays on the tab (nothing moves, nothing closes).
export default function ProfileTab({ settings }: { settings: ProfileSettings }) {
  const { t } = useTranslation('frame')
  const { t: ta } = useTranslation('account')
  const { user } = useAuth()
  const authRules = useAuthRules()
  const { draft, edit, save, status, loaded } = settings
  const st = status.profile

  const form = useFormValidation(
    { displayName: [required(), ...displayNameRules(authRules)], email: draft.email ? [emailRule()] : [] },
    { displayName: draft.displayName, email: draft.email },
  )

  const submit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!loaded || !form.attempt()) return
    void save('profile')
  }

  return (
    <SettingsSection
      icon={<User size={17} aria-hidden="true" />}
      title={ta('settings.profile.title')}
      hint="account-profile"
      onSubmit={submit}
      footer={
        <SettingsFooter saved={{ show: st.saved, text: t('account.saved') }}>
          <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={st.saving} disabled={!saveEnabled(loaded, false)}>
            <Save size={15} aria-hidden="true" /> {t('account.save')}
          </LoadingButton>
        </SettingsFooter>
      }
    >
      <SettingsRow fields label={t('account.username')} description={ta('settings.profile.usernameDesc')}>
        <Field name="username" label={t('account.username')} value={user?.username ?? ''} onChange={() => {}} disabled autoComplete="username" className="cl-set-field relative w-full max-w-[420px]" />
      </SettingsRow>
      <SettingsRow fields label={t('account.displayName')} description={ta('settings.profile.displayNameDesc')}>
        <Field {...form.field('displayName')} label={t('account.displayName')} value={draft.displayName} onChange={v => edit('profile', 'displayName', v)} disabled={!loaded}
          serverError={st.fields.displayName} autoComplete="name" className="cl-set-field relative w-full max-w-[420px]" />
      </SettingsRow>
      <SettingsRow fields label={t('account.email')} description={ta('settings.profile.emailDesc')}>
        <Field {...form.field('email')} label={t('account.email')} type="email" value={draft.email} onChange={v => edit('profile', 'email', v)} disabled={!loaded}
          serverError={st.fields.email} autoComplete="email" className="cl-set-field relative w-full max-w-[420px]" />
      </SettingsRow>
      {st.error != null && <SettingsNotice><ErrorNotice error={st.error} title={t('account.saveFailed')} /></SettingsNotice>}
    </SettingsSection>
  )
}
