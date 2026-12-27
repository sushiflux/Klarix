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
import { badgeLabel } from '../../pages/budget/overCount'
import { LogoMark, Wordmark } from '../brand/Logo'
import { APP_NAME } from '../../constants'
import Tip from './Tip'
import { useBudgetOverCount } from './useBudgetOverCount'

// Classes of the row parts, shared by every navigation row (leaf, locked leaf, administration, light/dark); the label is hidden in the
// rail. A section icon keeps its own colour (`tone` of the entry, tokens --c-nav-*) at rest, on hover and when active. The neutral rows
// (administration, light/dark) use NAV_ICON, which takes the row's hover and active colour through the nav-hover/nav-active variants.
const NAV_ICON_BASE = 'cl-nav-icon shrink-0'
const NAV_ICON = 'cl-nav-icon shrink-0 text-sidebar-icon nav-hover:text-sidebar-text-h nav-active:text-sidebar-text-h leicht:nav-hover:text-primary-text leicht:nav-active:text-primary-text'
const NAV_LABEL = 'cl-nav-label min-w-0 flex-1 wrap-anywhere rail:hidden'
// Budgets over their plan: a small filled count behind the label (expanded, in the destructive token with its own text token: >= 4.5:1 in
// all four looks) and a dot on the icon in the slim rail. Both come after the label / on top of the icon, so the row's label and height never move.
const NAV_BADGE = 'cl-nav-badge inline-flex h-[1.25rem] min-w-[1.25rem] shrink-0 items-center justify-center rounded-sm bg-danger px-[0.375rem] text-xs text-on-danger [font-weight:600] [line-height:1]'
const NAV_DOT = 'cl-nav-dot absolute top-[-4px] right-[-4px] h-[12px] w-[12px] rounded-[50%] bg-danger [border:2px_solid_var(--c-sidebar-bg)]'

interface NavLeaf {
  id: string
  to: string
  icon: typeof LayoutDashboard
  labelKey: string
  // Colour class of the section icon (a full literal, so Tailwind sees it)
  tone: string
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
  // Budgets of this month over their plan for the account chosen on the pages; 0 (nothing shown) while the budgets are off or no account exists
  const budgetsOver = useBudgetOverCount(settings.featureBudgets && hasAccounts)

  // The rail only exists on wide screens; a drawer always shows names
  const rail = collapsed && !drawer

  // A flat list, every page its own entry, one below the other (no groups, no sub-menus)
  const entries: NavLeaf[] = ([
    { id: 'dashboard', to: '/', icon: LayoutDashboard, labelKey: 'nav.dashboard', tone: 'text-nav-dashboard', end: true },
    { id: 'accounts', to: '/accounts', icon: Landmark, labelKey: 'nav.accounts', tone: 'text-nav-accounts' },
    { id: 'transactions', to: '/transactions', icon: Receipt, labelKey: 'nav.transactions', tone: 'text-nav-transactions', needsAccount: true },
    { id: 'budget', to: '/budget', icon: Wallet, labelKey: 'nav.budget', tone: 'text-nav-budget', needsAccount: true, show: settings.featureBudgets },
    { id: 'goals', to: '/goals', icon: PiggyBank, labelKey: 'nav.goals', tone: 'text-nav-goals', needsAccount: true, show: settings.featureGoals },
    { id: 'debts', to: '/debts', icon: CreditCard, labelKey: 'nav.debts', tone: 'text-nav-debts', needsAccount: true, show: settings.featureDebts },
    { id: 'categories', to: '/categories', icon: Tag, labelKey: 'nav.categories', tone: 'text-nav-categories', needsAccount: true },
    { id: 'anomalies', to: '/anomalies', icon: Sparkles, labelKey: 'nav.anomalies', tone: 'text-nav-anomalies', needsAccount: true },
  ] as NavLeaf[]).filter(e => e.show !== false)

  const cls = (active: boolean, extra = '') => 'cl-nav-item' + (active ? ' active' : '') + (extra ? ' ' + extra : '')
  const lockedReason = t('nav.needsAccount')

  const renderLocked = ({ id, icon: Icon, tone }: NavLeaf, label: string) => (
    <Tip key={id} label={`${label}: ${lockedReason}`} side="right" block>
      <span className={cls(false, 'cl-nav-item--disabled')} role="link" aria-disabled="true" tabIndex={0}>
        <Icon size={18} className={`${NAV_ICON_BASE} ${tone}`} aria-hidden="true" />
        <span className={NAV_LABEL}>{label}</span>
        <span className="cl-sr-only">{lockedReason}</span>
      </span>
    </Tip>
  )

  const renderLeaf = (e: NavLeaf) => {
    const Icon = e.icon
    const label = t(e.labelKey)
    if (e.needsAccount && accountsChecked && !hasAccounts) return renderLocked(e, label)
    const icon = <Icon size={18} className={`${NAV_ICON_BASE} ${e.tone}`} aria-hidden="true" />
    // The budget entry may carry the count of budgets over their plan; every other entry is a plain row
    const over = e.id === 'budget' ? budgetsOver : 0
    const overText = over > 0 ? t('nav.budgetOver', { count: over }) : ''
    const named = over > 0 ? `${label}: ${overText}` : label
    return (
      <Tip key={e.id} label={named} side="right" block disabled={!rail}>
        <NavLink to={e.to} end={e.end} onClick={onNavigate}
          className={({ isActive }) => cls(isActive)} aria-label={rail ? named : undefined}>
          {e.id === 'budget' ? (
            <span className="relative inline-flex shrink-0">
              {icon}
              {rail && over > 0 && <span className={NAV_DOT} aria-hidden="true" />}
            </span>
          ) : icon}
          <span className={NAV_LABEL}>{label}</span>
          {!rail && over > 0 && (
            <>
              <Tip label={overText} side="right">
                <span className={NAV_BADGE} aria-hidden="true">{badgeLabel(over)}</span>
              </Tip>
              <span className="cl-sr-only">{`: ${overText}`}</span>
            </>
          )}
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
        <div className="cl-sidebar-head flex h-(--topbar-h) shrink-0 items-center p-[0_0.5rem_0_1.125rem] [border-bottom:1px_solid_var(--c-sidebar-border)] rail:justify-center rail:p-0">
          <Link to="/" className="cl-logo flex min-w-0 items-center [text-decoration:none]" onClick={onNavigate} aria-label={APP_NAME}>
            {/* The wordmark where it fits; the slim rail only has room for the mark. Both keep the head at the same height. */}
            {rail ? <LogoMark size={28} className="cl-logo-img h-auto w-[28px] shrink-0" /> : <Wordmark width={116} className="cl-logo-wordmark h-auto shrink-0" />}
          </Link>
        </div>

        {/* Collapse row (a search field would sit next to it) */}
        {!drawer && (
          <div className="cl-sidebar-tools flex shrink-0 items-center justify-end p-[0.25rem_0.5rem] rail:justify-center rail:p-[0.25rem_0]">
            <Tip label={toggleLabel} side="right">
              <button type="button" className="cl-icon-btn cl-collapse-btn" onClick={onToggleCollapsed}
                aria-label={toggleLabel} aria-expanded={!collapsed} aria-controls="cl-sidebar-nav">
                {collapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
              </button>
            </Tip>
          </div>
        )}

        <nav className="cl-nav cl-scroll min-h-0 flex-1 overflow-x-hidden overflow-y-auto p-[0.25rem_0]" id="cl-sidebar-nav" aria-label={t('nav.main')}>
          {entries.map(renderLeaf)}
        </nav>

        {/* Pinned at the bottom: the app administration (admins only; the personal settings are in the user menu at the top), then
            the light/dark switch. The About page is reached from the settings page. The icons sit on the same vertical axis as the
            icons of the rows above (the rows start 1.125rem in). */}
        <div className="cl-sidebar-pinned shrink-0 pt-1 pb-1 [border-top:1px_solid_var(--c-sidebar-border)]">
          {user?.isAdmin && (
            <Tip label={adminLabel} side="right" block disabled={!rail}>
              <NavLink to="/admin" onClick={onNavigate} className={({ isActive }) => cls(isActive)} aria-label={rail ? adminLabel : undefined}>
                <SlidersHorizontal size={18} className={NAV_ICON} aria-hidden="true" />
                <span className={NAV_LABEL}>{adminLabel}</span>
              </NavLink>
            </Tip>
          )}
          {/* An action, not a page: the same row as a navigation entry, but never marked active */}
          <Tip label={themeShort} side="right" block disabled={!rail}>
            <button type="button" className="cl-nav-item cl-nav-item--action" onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
              aria-label={rail ? themeLabel : undefined}>
              {theme === 'dark' ? <Sun size={18} className={NAV_ICON} aria-hidden="true" /> : <Moon size={18} className={NAV_ICON} aria-hidden="true" />}
              <span className={NAV_LABEL}>{themeShort}</span>
            </button>
          </Tip>
        </div>
      </aside>
    </>
  )
}
