import { lazy, Suspense } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router'
import Segmented from '../../components/controls/Segmented'
import { useScreenHints } from '../../components/helper/useScreenHints'
import type { ScreenHints } from '../../components/helper/types'
import { useEdition } from '../../desktop/editionState'
import AdminAppSettings from './AdminAppSettings'
import { EMPTY } from './classes'

const AdminServer = lazy(() => import('./AdminServer'))
const AdminUsers = lazy(() => import('./AdminUsers'))
const AdminActivityLog = lazy(() => import('./AdminActivityLog'))

const ADMIN_TABS = ['general', 'security', 'system', 'server', 'users', 'log'] as const
// The Windows program has "Program" instead of "Server": updates, start with Windows, the data folder, the database and the PC's resources
const DESKTOP_ADMIN_TABS = ['general', 'security', 'system', 'program', 'users', 'log'] as const
type AdminTab = typeof ADMIN_TABS[number] | typeof DESKTOP_ADMIN_TABS[number]

// Hints of this screen (live helper). Controls that are not on the current tab are skipped. Texts: admin:hints.<id>.title / .body
const SCREEN_HINTS: ScreenHints = {
  screen: 'admin',
  steps: [
    { id: 'tabs', target: 'admin-tabs', titleKey: 'admin:hints.tabs.title', bodyKey: 'admin:hints.tabs.body' },
    { id: 'modules', target: 'admin-modules', titleKey: 'admin:hints.modules.title', bodyKey: 'admin:hints.modules.body' },
    { id: 'announcement', target: 'admin-announcement', titleKey: 'admin:hints.announcement.title', bodyKey: 'admin:hints.announcement.body' },
    { id: 'policy', target: 'admin-policy', titleKey: 'admin:hints.policy.title', bodyKey: 'admin:hints.policy.body' },
    { id: 'maintenance', target: 'admin-maintenance', titleKey: 'admin:hints.maintenance.title', bodyKey: 'admin:hints.maintenance.body' },
    { id: 'program', target: 'admin-program', titleKey: 'admin:hints.program.title', bodyKey: 'admin:hints.program.body' },
    { id: 'save', target: 'admin-save', titleKey: 'admin:hints.save.title', bodyKey: 'admin:hints.save.body' },
  ],
}

// App-Administration: ONE page for administrators (the server checks the role on every call as well). Everything that changes the
// instance lives here, grouped by topic in the shared segmented tab bar; the active tab is in the URL (?tab=...).
// The three settings tabs share one component, so edits survive switching between them.
export default function AdminHub() {
  const { t } = useTranslation('frame')
  const [params, setParams] = useSearchParams()
  const { desktop } = useEdition()
  useScreenHints(SCREEN_HINTS)
  const tabs: readonly AdminTab[] = desktop ? DESKTOP_ADMIN_TABS : ADMIN_TABS
  const tabParam = params.get('tab') ?? 'general'
  // A tab switch starts the new tab clean: filters, pages and dialogs of the previous tab do not follow
  const setTab = (v: AdminTab) => setParams(v === 'general' ? {} : { tab: v }, { replace: true })
  const tab: AdminTab = (tabs as readonly string[]).includes(tabParam) ? (tabParam as AdminTab) : 'general'
  const settingsSection = tab === 'general' || tab === 'security' || tab === 'system' || tab === 'program' ? tab : null

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('nav.administration')}</h1>
          <div className="cl-page-sub">{t('admin.sub')}</div>
        </div>
      </div>

      <div className="cl-admin-tabs mb-5" data-hint="admin-tabs">
        <Segmented<AdminTab>
          ariaLabel={t('admin.tabs')}
          value={tab}
          onChange={setTab}
          options={tabs.map(id => ({ value: id, label: t(`admin.tab.${id}`) }))}
        />
      </div>

      {settingsSection && <AdminAppSettings section={settingsSection} />}
      <Suspense fallback={<div className={EMPTY}><span className="cl-spinner" /></div>}>
        {tab === 'server' && <AdminServer />}
        {tab === 'users' && <AdminUsers />}
        {tab === 'log' && <AdminActivityLog />}
      </Suspense>
    </div>
  )
}
