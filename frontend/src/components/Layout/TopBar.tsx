import { Link, NavLink, useLocation } from 'react-router'
import { useTranslation } from 'react-i18next'
import { Menu, BookOpen, CircleHelp, Settings } from 'lucide-react'
import { useAuth } from '../../context/AuthContext'
import { Wordmark } from '../brand/Logo'
import InfoIcon from '../update/InfoIcon'
import UserMenu from './UserMenu'
import Tip from './Tip'
import { useHelper } from '../helper/useHelper'
import { manualHref } from '../helper/helperConfig'
import { useLanguage } from '../../hooks/useLanguage'
import { useEdition } from '../../desktop/editionState'
import WindowControls from '../../desktop/WindowControls'

// The page of the "i": Settings, tab "Hilfe und Info" (version, update slot for administrators, help, licences)
const INFO_PATH = '/profile'
const INFO_TO = `${INFO_PATH}?tab=help`

interface Props {
  // Narrow screens: the sidebar is a drawer, opened by this button
  showMenuButton: boolean
  drawerOpen: boolean
  onMenu: () => void
}

// One neutral top bar on every page (same height, layout and colours for every theme). Left: the drawer button on narrow screens.
// Right: three separate buttons of the same size and style, live helper "?" (hints of the current page), manual and "i" (Settings -> "Hilfe und Info",
// which carries the update mark for administrators), then app administration (admins only) and the user group.
export default function TopBar({ showMenuButton, drawerOpen, onMenu }: Props) {
  const { t } = useTranslation('frame')
  const { user } = useAuth()
  const { desktop } = useEdition()
  const helper = useHelper()
  const { language } = useLanguage()
  const manual = manualHref(helper.screen, language)
  const { pathname, search } = useLocation()
  const onInfoPage = pathname === INFO_PATH && new URLSearchParams(search).get('tab') === 'help'

  return (
    <header className={'cl-topbar z-30 flex h-(--topbar-h) shrink-0 items-center gap-2 ' + (desktop ? 'to-600:gap-1 to-420:gap-0 ' : '') + '[background:var(--c-topbar-bg)] [border-bottom:1px_solid_var(--c-border)] leicht:[background:var(--c-topbar-bg)] leicht:[border-bottom-color:transparent] ' + (desktop ? 'p-[0_0_0_1rem] to-600:p-[0_0_0_0.5rem] to-420:p-[0_0_0_0.25rem]' : 'p-[0_0.75rem_0_1rem] to-600:p-[0_0.5rem] to-420:p-[0_0.25rem]')}>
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
        {/* The same icon for everybody; the update mark (and the slot behind it) exists for administrators only */}
        <InfoIcon to={INFO_TO} current={onInfoPage} className={onInfoPage ? 'active' : ''} buttonProps={{ 'data-hint': 'info' }} />
        {user?.isAdmin && (
          <Tip label={t('nav.administration')} side="bottom">
            <NavLink to="/admin" className={({ isActive }) => 'cl-icon-btn cl-topbtn' + (isActive ? ' active' : '')} aria-label={t('nav.administration')} data-hint="admin">
              <Settings size={20} />
            </NavLink>
          </Tip>
        )}
        <UserMenu />
      </div>
      {/* Windows program: the bar is the title bar, the window buttons close it at the right edge */}
      {desktop && <WindowControls />}
    </header>
  )
}
