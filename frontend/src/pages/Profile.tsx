import { useMemo } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router'
import { LifeBuoy, Palette, ShieldCheck, User } from 'lucide-react'
import Segmented from '../components/controls/Segmented'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import ProfileTab from './settings/ProfileTab'
import AppearanceTab from './settings/AppearanceTab'
import SecurityTab from './settings/SecurityTab'
import HelpTab from './settings/HelpTab'
import { useProfileSettings } from './settings/useProfileSettings'
import { useEdition } from '../desktop/editionState'

// Tab ids are English and live in the URL (?tab=...); unknown values fall back to the first tab.
const SETTINGS_TABS = ['profile', 'appearance', 'security', 'help'] as const
type SettingsTab = typeof SETTINGS_TABS[number]

// Hints of this screen (live helper): each target carries data-hint="<target>" in the tabs. A control that is not on the current tab
// is skipped. Texts: account:hints.<id>.title / .body
const SCREEN_HINTS: ScreenHints = {
  screen: 'account',
  steps: [
    { id: 'tabs', target: 'account-tabs', titleKey: 'account:hints.tabs.title', bodyKey: 'account:hints.tabs.body' },
    { id: 'profile', target: 'account-profile', titleKey: 'account:hints.profile.title', bodyKey: 'account:hints.profile.body' },
    { id: 'appearance', target: 'account-appearance', titleKey: 'account:hints.appearance.title', bodyKey: 'account:hints.appearance.body' },
    { id: 'password', target: 'account-password', titleKey: 'account:hints.password.title', bodyKey: 'account:hints.password.body' },
    { id: 'twofa', target: 'account-twofa', titleKey: 'account:hints.twofa.title', bodyKey: 'account:hints.twofa.body' },
    { id: 'passkeys', target: 'account-passkeys', titleKey: 'account:hints.passkeys.title', bodyKey: 'account:hints.passkeys.body' },
    { id: 'updateSlot', target: 'update-slot', titleKey: 'account:hints.updateSlot.title', bodyKey: 'account:hints.updateSlot.body' },
    { id: 'restart', target: 'account-helper', titleKey: 'account:hints.restart.title', bodyKey: 'account:hints.restart.body' },
    { id: 'helper', target: 'helper', titleKey: 'account:hints.helper.title', bodyKey: 'account:hints.helper.body' },
    { id: 'info', target: 'info', titleKey: 'account:hints.info.title', bodyKey: 'account:hints.info.body' },
  ],
}

// "Einstellungen": the signed-in person's OWN options only, grouped by topic in the shared segmented tab bar (active tab in the URL).
// Inside a tab the sections stand one below the other, each with ONE full-width panel, so every panel has the same left and right edge.
// Everything that changes the instance lives under "App-Administration". Saving never leaves the tab.
export default function Profile() {
  const { t } = useTranslation('frame')
  const { t: ta } = useTranslation('account')
  const [params, setParams] = useSearchParams()
  const { passkeys } = useEdition()
  // No passkey section in the program, so no hint pointing at it
  const hints = useMemo<ScreenHints>(() => (passkeys ? SCREEN_HINTS : { ...SCREEN_HINTS, steps: SCREEN_HINTS.steps.filter((s) => s.id !== 'passkeys') }), [passkeys])
  useScreenHints(hints)
  const settings = useProfileSettings()

  const tabParam = params.get('tab') ?? 'profile'
  const tab: SettingsTab = (SETTINGS_TABS as readonly string[]).includes(tabParam) ? (tabParam as SettingsTab) : 'profile'
  // A tab switch starts the new tab clean: open dialogs and the licence list of the previous tab do not follow
  const setTab = (v: SettingsTab) => setParams(v === 'profile' ? {} : { tab: v }, { replace: true })

  const icons: Record<SettingsTab, React.ReactNode> = {
    profile: <User size={14} aria-hidden="true" />,
    appearance: <Palette size={14} aria-hidden="true" />,
    security: <ShieldCheck size={14} aria-hidden="true" />,
    help: <LifeBuoy size={14} aria-hidden="true" />,
  }

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('account.title')}</h1>
          <div className="cl-page-sub">{t('account.sub')}</div>
        </div>
      </div>

      {settings.loadError != null && <div className="cl-account-error"><ErrorNotice error={settings.loadError} title={t('account.loadFailed')} /></div>}

      <div className="cl-set-tabs mb-5">
        <Segmented<SettingsTab>
          ariaLabel={ta('settings.tabs.label')}
          value={tab}
          onChange={setTab}
          data-hint="account-tabs"
          options={SETTINGS_TABS.map(id => ({ value: id, label: ta(`settings.tabs.${id}`), icon: icons[id] }))}
        />
      </div>

      <div className="cl-set-stack flex flex-col gap-7 to-640:gap-[1.375rem]">
        {tab === 'profile' && <ProfileTab settings={settings} />}
        {tab === 'appearance' && <AppearanceTab settings={settings} />}
        {tab === 'security' && <SecurityTab />}
        {tab === 'help' && <HelpTab />}
      </div>
    </div>
  )
}
