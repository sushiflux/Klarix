import { NavLink, Link } from 'react-router'
import { useTranslation } from 'react-i18next'
import {
  LayoutDashboard, Receipt, Wallet, PiggyBank, Landmark, CreditCard, Tag, Sparkles, SlidersHorizontal,
  PanelLeftClose, PanelLeftOpen, Sun, Moon,
} from 'lucide-react'
import { useAuth } from '../../context/AuthContext'
import { useTheme } from '../../context/ThemeContext'
import { useAppSettings } from '../../context/AppSettingsContext'
import { useAccountsPresence } from '../../context/AccountsContext'
import { LogoMark, Wordmark } from '../brand/Logo'
import { APP_NAME } from '../../constants'
import Tip from './Tip'

interface NavLeaf {
  id: string
  to: string
  icon: typeof LayoutDashboard
  labelKey: string
  end?: boolean
  // Needs at least one bank account (every page behind it assumes one)
  needsAccount?: boolean
  show?: boolean
}

interface Props {
  collapsed: boolean
  onToggleCollapsed: () => void
  // Drawer mode (narrow screens): always the full tree, closes after every navigation
  drawer: boolean
  drawerOpen: boolean
  // False until the account check of this user has finished (rows that need an account are not locked before that)
  accountsChecked: boolean
  onNavigate: () => void
}

export default function Sidebar({ collapsed, onToggleCollapsed, drawer, drawerOpen, accountsChecked, onNavigate }: Props) {
  const { t } = useTranslation('frame')
  const { user } = useAuth()
  const { theme, setTheme } = useTheme()
  const settings = useAppSettings()
  const { hasAccounts } = useAccountsPresence()

  // The rail only exists on wide screens; a drawer always shows names
  const rail = collapsed && !drawer

  // A flat list, every page its own entry, one below the other (no groups, no sub-menus)
  const entries: NavLeaf[] = ([
    { id: 'dashboard', to: '/', icon: LayoutDashboard, labelKey: 'nav.dashboard', end: true },
    { id: 'accounts', to: '/accounts', icon: Landmark, labelKey: 'nav.accounts' },
    { id: 'transactions', to: '/transactions', icon: Receipt, labelKey: 'nav.transactions', needsAccount: true },
    { id: 'budget', to: '/budget', icon: Wallet, labelKey: 'nav.budget', needsAccount: true, show: settings.featureBudgets },
    { id: 'goals', to: '/goals', icon: PiggyBank, labelKey: 'nav.goals', needsAccount: true, show: settings.featureGoals },
    { id: 'debts', to: '/debts', icon: CreditCard, labelKey: 'nav.debts', needsAccount: true, show: settings.featureDebts },
    { id: 'categories', to: '/categories', icon: Tag, labelKey: 'nav.categories', needsAccount: true },
    { id: 'anomalies', to: '/anomalies', icon: Sparkles, labelKey: 'nav.anomalies', needsAccount: true },
  ] as NavLeaf[]).filter(e => e.show !== false)

  const cls = (active: boolean, extra = '') => 'cl-nav-item' + (active ? ' active' : '') + (extra ? ' ' + extra : '')
  const lockedReason = t('nav.needsAccount')

  const renderLocked = (id: string, Icon: typeof LayoutDashboard, label: string) => (
    <Tip key={id} label={`${label}: ${lockedReason}`} side="right" block>
      <span className={cls(false, 'cl-nav-item--disabled')} role="link" aria-disabled="true" tabIndex={0}>
        <Icon size={18} className="cl-nav-icon" aria-hidden="true" />
        <span className="cl-nav-label">{label}</span>
        <span className="cl-sr-only">{lockedReason}</span>
      </span>
    </Tip>
  )

  const renderLeaf = (e: NavLeaf) => {
    const Icon = e.icon
    const label = t(e.labelKey)
    if (e.needsAccount && accountsChecked && !hasAccounts) return renderLocked(e.id, Icon, label)
    return (
      <Tip key={e.id} label={label} side="right" block disabled={!rail}>
        <NavLink to={e.to} end={e.end} onClick={onNavigate}
          className={({ isActive }) => cls(isActive)} aria-label={rail ? label : undefined}>
          <Icon size={18} className="cl-nav-icon" aria-hidden="true" />
          <span className="cl-nav-label">{label}</span>
        </NavLink>
      </Tip>
    )
  }

  const adminLabel = t('nav.administration')
  const toggleLabel = collapsed ? t('nav.expand') : t('nav.collapse')
  // The button names what a click does: it switches to the other theme
  const themeLabel = theme === 'dark' ? t('nav.themeToLight') : t('nav.themeToDark')
  // Short visible name of the row (the long text above stays the accessible name where the row shows only its icon)
  const themeShort = theme === 'dark' ? t('nav.themeShortLight') : t('nav.themeShortDark')

  return (
    <>
      {drawer && drawerOpen && <div className="cl-sidebar-backdrop" onClick={onNavigate} aria-hidden="true" />}
      <aside
        id="cl-sidebar"
        className={'cl-sidebar' + (rail ? ' cl-sidebar--rail' : '') + (drawer ? ' cl-sidebar--drawer' : '') + (drawer && drawerOpen ? ' open' : '')}
        aria-label={t('nav.label')}
        {...(drawer && !drawerOpen ? { inert: true } : {})}
      >
        <div className="cl-sidebar-head">
          <Link to="/" className="cl-logo" onClick={onNavigate} aria-label={APP_NAME}>
            {/* The wordmark where it fits; the slim rail only has room for the mark. Both keep the head at the same height. */}
            {rail ? <LogoMark size={28} className="cl-logo-img" /> : <Wordmark width={116} className="cl-logo-wordmark" />}
          </Link>
        </div>

        {/* Collapse row (a search field would sit next to it) */}
        {!drawer && (
          <div className="cl-sidebar-tools">
            <Tip label={toggleLabel} side="right">
              <button type="button" className="cl-icon-btn cl-collapse-btn" onClick={onToggleCollapsed}
                aria-label={toggleLabel} aria-expanded={!collapsed} aria-controls="cl-sidebar-nav">
                {collapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
              </button>
            </Tip>
          </div>
        )}

        <nav className="cl-nav cl-scroll" id="cl-sidebar-nav" aria-label={t('nav.main')}>
          {entries.map(renderLeaf)}
        </nav>

        {/* Pinned at the bottom: the app administration (admins only; the personal settings are in the user menu at the top), then
            the light/dark switch. The About page is reached from the settings page. */}
        <div className="cl-sidebar-pinned">
          {user?.isAdmin && (
            <Tip label={adminLabel} side="right" block disabled={!rail}>
              <NavLink to="/admin" onClick={onNavigate} className={({ isActive }) => cls(isActive)} aria-label={rail ? adminLabel : undefined}>
                <SlidersHorizontal size={18} className="cl-nav-icon" aria-hidden="true" />
                <span className="cl-nav-label">{adminLabel}</span>
              </NavLink>
            </Tip>
          )}
          {/* An action, not a page: the same row as a navigation entry, but never marked active */}
          <Tip label={themeShort} side="right" block disabled={!rail}>
            <button type="button" className="cl-nav-item cl-nav-item--action" onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
              aria-label={rail ? themeLabel : undefined}>
              {theme === 'dark' ? <Sun size={18} className="cl-nav-icon" aria-hidden="true" /> : <Moon size={18} className="cl-nav-icon" aria-hidden="true" />}
              <span className="cl-nav-label">{themeShort}</span>
            </button>
          </Tip>
        </div>
      </aside>
    </>
  )
}
