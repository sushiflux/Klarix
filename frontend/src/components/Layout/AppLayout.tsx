import { useEffect, useState } from 'react'
import { Outlet, Navigate, useLocation } from 'react-router'
import { useTranslation } from 'react-i18next'
import { Info, TriangleAlert, OctagonAlert, X } from 'lucide-react'
import Sidebar from './Sidebar'
import TopBar from './TopBar'
import { useSidebarState } from './useSidebarState'
import WhatsNewGate from '../whatsnew/WhatsNewGate'
import UpdateProvider from '../update/UpdateProvider'
import LiveHelper from '../helper/LiveHelper'
import { useAuth } from '../../context/AuthContext'
import { useAppSettings } from '../../context/AppSettingsContext'
import { useAccountsPresence } from '../../context/AccountsContext'
import { STORAGE_KEYS } from '../../storage/keys'

const ANNOUNCEMENT = {
  info:    { cls: 'info',    icon: Info },
  warning: { cls: 'warning', icon: TriangleAlert },
  error:   { cls: 'error',   icon: OctagonAlert },
} as const

// Routes that stay reachable without a single account: every other protected page hangs on at least one account and would
// render empty or broken. /accounts is the only way to create the first one, /profile and /about stay reachable so a new user
// can still change the language or read the About page. The dashboard is always reachable: without an account it shows an empty
// state that leads to creating the first one.
const ROUTES_WITHOUT_ACCOUNT = ['/', '/accounts', '/profile', '/about']
// The administration is reachable before the first account exists (a fresh installation is configured there)
const reachableWithoutAccount = (path: string) => ROUTES_WITHOUT_ACCOUNT.includes(path) || path === '/admin' || path.startsWith('/admin/')

function dismissedKey(text: string) { return STORAGE_KEYS.announcementDismissed + text }

export default function AppLayout() {
  const { t } = useTranslation('frame')
  const { user, loading } = useAuth()
  const settings = useAppSettings()
  const { hasAccounts, loading: accountsLoading } = useAccountsPresence()
  const location = useLocation()
  const sidebar = useSidebarState()
  const [dismissed, setDismissed] = useState<string | null>(null)

  // `loading` of the presence context is true from the first render of a signed-in user until the first answer arrived, so F5 on any
  // page is never mistaken for "no accounts" and sent to /accounts.
  const accountsChecked = !accountsLoading

  // The drawer belongs to the page it was opened on: navigating closes it by itself (no effect, derived from the path)
  const [drawerPath, setDrawerPath] = useState<string | null>(null)
  const drawerOpen = sidebar.narrow && drawerPath === location.pathname
  const setDrawerOpen = (v: boolean) => setDrawerPath(v ? location.pathname : null)

  // Esc closes the drawer
  useEffect(() => {
    if (!drawerOpen) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setDrawerPath(null) }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [drawerOpen])

  if (loading) return null
  if (!user) return <Navigate to="/login" replace />

  // Server-enforced flags: while one is set, only the matching screen is usable
  if (user.mustChangePassword) return <Navigate to="/change-password" replace />
  if (user.mustSetup2FA) return <Navigate to="/setup-2fa" replace />

  // Only redirect once the account check has finished, otherwise a user WITH accounts would be sent to /accounts before
  // GET /api/accounts has answered. The dashboard ("/") is exempt: it shows an empty state without an account.
  if (accountsChecked && !hasAccounts && !reachableWithoutAccount(location.pathname)) {
    return <Navigate to="/accounts" replace />
  }

  const text = settings.announcementEnabled ? settings.announcementText : ''
  let isDismissed = dismissed === text
  if (!isDismissed && text) {
    try { isDismissed = sessionStorage.getItem(dismissedKey(text)) === '1' } catch { /* stays visible */ }
  }
  const ann = text && !isDismissed
    ? ANNOUNCEMENT[settings.announcementType as keyof typeof ANNOUNCEMENT] ?? ANNOUNCEMENT.info
    : null
  const AnnIcon = ann?.icon

  return (
    // One update state for the whole signed-in area: the "i" in the top bar, the slot on "Hilfe und Info" and the settings read it
    <UpdateProvider>
    <div className="cl-layout">
      <Sidebar
        collapsed={sidebar.collapsed}
        onToggleCollapsed={() => sidebar.setCollapsed(!sidebar.collapsed)}
        drawer={sidebar.narrow}
        drawerOpen={drawerOpen}
        accountsChecked={accountsChecked}
        onNavigate={() => setDrawerOpen(false)}
      />
      <div className="cl-shell-main relative flex min-w-0 flex-1 flex-col">
        <TopBar showMenuButton={sidebar.narrow} drawerOpen={drawerOpen} onMenu={() => setDrawerOpen(!drawerOpen)} />
        {/* A rare banner lies over the content (it does not push the page down) */}
        {ann && AnnIcon && (
          <div className={`cl-announcement cl-announcement--${ann.cls}`} role="status">
            <AnnIcon size={16} aria-hidden="true" />
            <span className="cl-announcement-text flex-1 wrap-anywhere p-[0.5rem_0]">{text}</span>
            <button type="button" className="cl-icon-btn cl-announcement-close" aria-label={t('announcement.dismiss')}
              onClick={() => {
                setDismissed(text)
                try { sessionStorage.setItem(dismissedKey(text), '1') } catch { /* this tab only */ }
              }}>
              <X size={16} />
            </button>
          </div>
        )}
        <main className="cl-main cl-scroll min-h-0 min-w-0 flex-1 overflow-y-auto" id="cl-main">
          <Outlet />
        </main>
      </div>
      <WhatsNewGate />
      <LiveHelper />
    </div>
    </UpdateProvider>
  )
}
