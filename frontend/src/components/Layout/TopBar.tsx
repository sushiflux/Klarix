import { Link, NavLink } from 'react-router'
import { useTranslation } from 'react-i18next'
import { Menu, BookOpen, CircleHelp, Settings } from 'lucide-react'
import { useAuth } from '../../context/AuthContext'
import { Wordmark } from '../brand/Logo'
import UpdateNotice from '../update/UpdateNotice'
import UserMenu from './UserMenu'
import Tip from './Tip'
import { useHelper } from '../helper/useHelper'
import { manualHref } from '../helper/helperConfig'
import { useLanguage } from '../../hooks/useLanguage'

interface Props {
  // Narrow screens: the sidebar is a drawer, opened by this button
  showMenuButton: boolean
  drawerOpen: boolean
  onMenu: () => void
}

// One neutral top bar on every page (same height, layout and colours for every theme). Left: the drawer button on narrow screens.
// Right: live helper "?" (hints of the current page), manual, update notice and app administration (admins only), then the user group.
export default function TopBar({ showMenuButton, drawerOpen, onMenu }: Props) {
  const { t } = useTranslation('frame')
  const { user } = useAuth()
  const helper = useHelper()
  const { language } = useLanguage()
  const manual = manualHref(helper.screen, language)

  return (
    <header className="cl-topbar z-30 flex h-(--topbar-h) shrink-0 items-center gap-2 p-[0_0.75rem_0_1rem] [background:var(--c-topbar-bg)] [border-bottom:1px_solid_var(--c-border)] leicht:[background:var(--c-topbar-bg)] leicht:[border-bottom-color:transparent] to-600:p-[0_0.5rem]">
      {showMenuButton && (
        <button type="button" className="cl-icon-btn cl-topbtn" onClick={onMenu} aria-label={t('topbar.menu')}
          aria-expanded={drawerOpen} aria-controls="cl-sidebar">
          <Menu size={20} />
        </button>
      )}
      {showMenuButton && <Link to="/" className="cl-topbar-brand flex items-center [text-decoration:none] to-600:hidden"><Wordmark width={96} /></Link>}
      <div className="cl-topbar-spacer flex-1" />

      <div className="cl-topbar-actions flex items-center gap-1 to-600:gap-0">
        <Tip label={t('topbar.helper')} side="bottom">
          <button type="button" className="cl-icon-btn cl-topbtn" aria-label={t('topbar.helper')} data-hint="helper" onClick={helper.show}>
            <CircleHelp size={20} />
          </button>
        </Tip>
        {/* The manual is part of the app (public/handbuch): its own tab, the chapter of the screen on display, in the UI language */}
        {manual && (
          <Tip label={t('topbar.manual')} side="bottom">
            <a className="cl-icon-btn cl-topbtn" href={manual} target="_blank" rel="noopener noreferrer" aria-label={t('topbar.manual')} data-hint="manual">
              <BookOpen size={20} />
            </a>
          </Tip>
        )}
        {user?.isAdmin && <UpdateNotice />}
        {user?.isAdmin && (
          <Tip label={t('nav.administration')} side="bottom">
            <NavLink to="/admin" className={({ isActive }) => 'cl-icon-btn cl-topbtn' + (isActive ? ' active' : '')} aria-label={t('nav.administration')} data-hint="admin">
              <Settings size={20} />
            </NavLink>
          </Tip>
        )}
        <UserMenu />
      </div>
    </header>
  )
}
