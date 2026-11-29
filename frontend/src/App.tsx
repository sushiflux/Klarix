import { lazy, Suspense, useEffect } from 'react'
import { BrowserRouter, Routes, Route, Navigate, useLocation, useNavigate } from 'react-router'
import { AuthProvider } from './context/AuthContext'
import { ThemeProvider } from './context/ThemeContext'
import { DesignProvider } from './components/design/DesignProvider'
import AppLayout from './components/Layout/AppLayout'
import RequireAdmin from './components/Layout/RequireAdmin'
import Login from './pages/Login'
import SessionTimeout from './components/shared/SessionTimeout'
import StatusPage from './components/status/StatusPage'
import { DevModeProvider } from './context/DevModeContext'
import { AppSettingsProvider } from './context/AppSettingsContext'
import { AccountsPresenceProvider } from './context/AccountsContext'
import { IconPackProvider } from './context/IconPackContext'
import { AUTH_SIGNAL_EVENT, type AuthSignalDetail } from './api/client'
import './styles/variables.css'
import './styles/base.css'
import './styles/layout.css'
import './styles/components.css'
import './styles/pages/login.css'
import './styles/pages/kanban.css'
import './styles/pages/accounts.css'
import './styles/pages/debts.css'
import './styles/pages/goals.css'
import './styles/pages/budget.css'
import './styles/pages/admin.css'
import './styles/pages/profile.css'
import './styles/pages/settings.css'
import './styles/pages/recurring.css'
import './styles/pages/categories.css'

// All pages except Login are code-split with React.lazy(): Login is the only page that is certain to be needed on the first visit
// (before sign-in), every other page is loaded when it is really visited.
const Dashboard          = lazy(() => import('./pages/Dashboard'))
const Transactions       = lazy(() => import('./pages/Transactions'))
const Budget             = lazy(() => import('./pages/Budget'))
const Categories         = lazy(() => import('./pages/Categories'))
const Goals              = lazy(() => import('./pages/Goals'))
const Accounts           = lazy(() => import('./pages/Accounts'))
const Debts              = lazy(() => import('./pages/Debts'))
const Anomalies          = lazy(() => import('./pages/Anomalies'))
const AdminHub           = lazy(() => import('./pages/admin/AdminHub'))
const Profile            = lazy(() => import('./pages/Profile'))
const ChangePassword     = lazy(() => import('./pages/ChangePassword'))
const Setup2FA           = lazy(() => import('./pages/Setup2FA'))
const Countdown          = lazy(() => import('./pages/Countdown'))

// Lean full-screen fallback while a page chunk loads
function PageLoading() {
  return (
    <div className="cl-page-loading">
      <div className="cl-spinner" />
    </div>
  )
}

// The api client signals "password change required" / "2FA setup required" (403) with a window event; navigating through the
// router (no reload) keeps the app state. The listener is the one that owns both screens.
function AuthSignalListener() {
  const navigate = useNavigate()
  useEffect(() => {
    const onSignal = (e: Event) => {
      const detail = (e as CustomEvent<AuthSignalDetail>).detail
      if (!detail?.target) return
      e.preventDefault()
      navigate(detail.target, { replace: true })
    }
    window.addEventListener(AUTH_SIGNAL_EVENT, onSignal)
    return () => window.removeEventListener(AUTH_SIGNAL_EVENT, onSignal)
  }, [navigate])
  return null
}

// Old admin addresses (bookmarks) lead to the matching tab of the one App-Administration page
const adminTab = (tab: string) => <Navigate to={`/admin?tab=${tab}`} replace />

// The About page moved into the settings (tab "Hilfe und Info"); old links to /about keep working and keep an open licence list.
function AboutRedirect() {
  const { search } = useLocation()
  const licenses = new URLSearchParams(search).get('licenses') === '1'
  return <Navigate to={`/profile?tab=help${licenses ? '&licenses=1' : ''}`} replace />
}

export default function App() {
  const content = (
    <ThemeProvider>
      <DesignProvider>
      <AuthProvider>
        <AppSettingsProvider>
        <AccountsPresenceProvider>
        <IconPackProvider>
        <SessionTimeout />
        <BrowserRouter>
          <AuthSignalListener />
          <Suspense fallback={<PageLoading />}>
          <Routes>
            <Route path="/login"           element={<Login />} />
            <Route path="/change-password" element={<ChangePassword />} />
            <Route path="/setup-2fa"       element={<Setup2FA />} />
            <Route path="/countdown"       element={<Countdown />} />

            {/* ── Signed-in area ── */}
            <Route element={<AppLayout />}>
              <Route path="/"             element={<Dashboard />} />
              <Route path="/transactions" element={<Transactions />} />
              <Route path="/budget"       element={<Budget />} />
              <Route path="/goals"        element={<Goals />} />
              <Route path="/accounts"     element={<Accounts />} />
              <Route path="/debts"        element={<Debts />} />
              <Route path="/profile"      element={<Profile />} />
              <Route path="/categories"   element={<Categories />} />
              <Route path="/anomalies"    element={<Anomalies />} />
              <Route path="/about"        element={<AboutRedirect />} />

              {/* ── App-Administration: one page for administrators, tabs in the URL (?tab=) ── */}
              <Route element={<RequireAdmin />}>
                <Route path="/admin"              element={<AdminHub />} />
                <Route path="/admin/server"       element={adminTab('server')} />
                <Route path="/admin/database"     element={adminTab('server')} />
                <Route path="/admin/users"        element={adminTab('users')} />
                <Route path="/admin/settings"     element={adminTab('system')} />
                <Route path="/admin/app-settings" element={adminTab('general')} />
                <Route path="/admin/activity-log" element={adminTab('log')} />
              </Route>

              {/* Unknown address while signed in: the 404 page inside the frame (sidebar and top bar stay) */}
              <Route path="*" element={<StatusPage code={404} fullscreen={false} />} />
            </Route>

            <Route path="/settings" element={<Navigate to="/admin" replace />} />
          </Routes>
          </Suspense>
        </BrowserRouter>
        </IconPackProvider>
        </AccountsPresenceProvider>
        </AppSettingsProvider>
      </AuthProvider>
      </DesignProvider>
    </ThemeProvider>
  )

  if (import.meta.env.DEV) {
    return <DevModeProvider>{content}</DevModeProvider>
  }

  return content
}
