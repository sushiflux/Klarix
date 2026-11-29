import { useState } from 'react'
import { NavLink, Link, useLocation } from 'react-router'
import { useTranslation } from 'react-i18next'
import {
  LayoutDashboard, Receipt, Wallet, PiggyBank, Landmark, CreditCard, Tag, Sparkles, Info, UserRound, SlidersHorizontal,
  ChevronRight, PanelLeftClose, PanelLeftOpen, Banknote,
} from 'lucide-react'
import { useAuth } from '../../context/AuthContext'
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

interface NavGroup {
  id: string
  icon: typeof LayoutDashboard
  labelKey: string
  needsAccount?: boolean
  children: NavLeaf[]
}

type NavEntry = NavLeaf | NavGroup
const isGroup = (e: NavEntry): e is NavGroup => 'children' in e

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
  const settings = useAppSettings()
  const { hasAccounts } = useAccountsPresence()
  const location = useLocation()

  // The rail only exists on wide screens; a drawer always shows names
  const rail = collapsed && !drawer

  // Overview first, then the sections. A section with sub-pages is a group with a chevron.
  const entries: NavEntry[] = [
    { id: 'dashboard', to: '/', icon: LayoutDashboard, labelKey: 'nav.dashboard', end: true },
    { id: 'accounts', to: '/accounts', icon: Landmark, labelKey: 'nav.accounts' },
    {
      id: 'finance', icon: Banknote, labelKey: 'nav.finance', needsAccount: true,
      children: ([
        { id: 'transactions', to: '/transactions', icon: Receipt, labelKey: 'nav.transactions' },
        { id: 'budget', to: '/budget', icon: Wallet, labelKey: 'nav.budget', show: settings.featureBudgets },
        { id: 'goals', to: '/goals', icon: PiggyBank, labelKey: 'nav.goals', show: settings.featureGoals },
        { id: 'debts', to: '/debts', icon: CreditCard, labelKey: 'nav.debts', show: settings.featureDebts },
        { id: 'categories', to: '/categories', icon: Tag, labelKey: 'nav.categories' },
        { id: 'anomalies', to: '/anomalies', icon: Sparkles, labelKey: 'nav.anomalies' },
      ] as NavLeaf[]).filter(c => c.show !== false),
    },
  ]

  // Only one section is open at a time: the one of the current page, unless the user folded another one on this very page
  const activeGroup = entries.find(e => isGroup(e) && e.children.some(c => location.pathname === c.to || location.pathname.startsWith(c.to + '/')))?.id ?? null
  const [manual, setManual] = useState<{ path: string; group: string | null } | null>(null)
  const openGroup = manual && manual.path === location.pathname ? manual.group : activeGroup

  const toggleGroup = (id: string) =>
    setManual({ path: location.pathname, group: openGroup === id ? null : id })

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

  const renderLeaf = (e: NavLeaf, nested = false) => {
    const Icon = e.icon
    const label = t(e.labelKey)
    if (e.needsAccount && accountsChecked && !hasAccounts) return renderLocked(e.id, Icon, label)
    return (
      <Tip key={e.id} label={label} side="right" block disabled={!rail}>
        <NavLink to={e.to} end={e.end} onClick={onNavigate}
          className={({ isActive }) => cls(isActive, nested ? 'cl-nav-item--child' : '')} aria-label={rail ? label : undefined}>
          <Icon size={18} className="cl-nav-icon" aria-hidden="true" />
          <span className="cl-nav-label">{label}</span>
        </NavLink>
      </Tip>
    )
  }

  const renderGroup = (g: NavGroup) => {
    const Icon = g.icon
    const label = t(g.labelKey)
    if (g.needsAccount && accountsChecked && !hasAccounts) return renderLocked(g.id, Icon, label)
    const open = openGroup === g.id && !rail
    const isActive = activeGroup === g.id
    return (
      <div key={g.id} className="cl-nav-group">
        <Tip label={label} side="right" block disabled={!rail}>
          {rail ? (
            // In the rail the group is one icon that leads to its first page
            <NavLink to={g.children[0].to} onClick={onNavigate} aria-label={label} className={() => cls(isActive)}>
              <Icon size={18} className="cl-nav-icon" aria-hidden="true" />
            </NavLink>
          ) : (
            <button type="button" className={cls(isActive && !open, 'cl-nav-item--group')} aria-expanded={open}
              aria-controls={`cl-nav-sub-${g.id}`} onClick={() => toggleGroup(g.id)}>
              <Icon size={18} className="cl-nav-icon" aria-hidden="true" />
              <span className="cl-nav-label">{label}</span>
              <ChevronRight size={16} className={'cl-nav-chevron' + (open ? ' open' : '')} aria-hidden="true" />
            </button>
          )}
        </Tip>
        {open && (
          <div className="cl-nav-children" id={`cl-nav-sub-${g.id}`}>
            {g.children.map(c => renderLeaf(c, true))}
          </div>
        )}
      </div>
    )
  }

  const adminLabel = t('nav.administration')
  const accountLabel = t('nav.account')
  const aboutLabel = t('nav.about', { app: APP_NAME })
  const toggleLabel = collapsed ? t('nav.expand') : t('nav.collapse')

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
          {entries.map(e => isGroup(e) ? renderGroup(e) : renderLeaf(e))}
        </nav>

        {/* Pinned at the bottom: what applies to everything, as two separate entries */}
        <div className="cl-sidebar-pinned">
          {user?.isAdmin && (
            <Tip label={adminLabel} side="right" block disabled={!rail}>
              <NavLink to="/admin" onClick={onNavigate} className={({ isActive }) => cls(isActive)} aria-label={rail ? adminLabel : undefined}>
                <SlidersHorizontal size={18} className="cl-nav-icon" aria-hidden="true" />
                <span className="cl-nav-label">{adminLabel}</span>
              </NavLink>
            </Tip>
          )}
          <Tip label={accountLabel} side="right" block disabled={!rail}>
            <NavLink to="/profile" onClick={onNavigate} className={({ isActive }) => cls(isActive)} aria-label={rail ? accountLabel : undefined}>
              <UserRound size={18} className="cl-nav-icon" aria-hidden="true" />
              <span className="cl-nav-label">{accountLabel}</span>
            </NavLink>
          </Tip>
          {/* No footer: a small info icon opens the About page */}
          <div className="cl-sidebar-info">
            <Tip label={aboutLabel} side="right">
              <NavLink to="/about" onClick={onNavigate} className={({ isActive }) => 'cl-icon-btn cl-info-btn' + (isActive ? ' active' : '')} aria-label={aboutLabel}>
                <Info size={18} />
              </NavLink>
            </Tip>
          </div>
        </div>
      </aside>
    </>
  )
}
