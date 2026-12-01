import { useEffect, useId, useRef, useState } from 'react'
import { Link, useLocation } from 'react-router'
import { useTranslation } from 'react-i18next'
import { ChevronDown, LogOut, UserRound } from 'lucide-react'
import { useAuth } from '../../context/AuthContext'
import { useLanguage } from '../../hooks/useLanguage'
import Segmented from '../controls/Segmented'
import Tip from './Tip'

// The signed-in user's name is a button; the sign-out icon sits right next to it in ONE connected group (shared frame, thin
// divider). The dropdown hangs flush under the group: same width, one continuous outline. It holds the person's own items only
// (own settings, language). The light/dark switch has its own button in the sidebar. Everything that changes the instance lives under "App-Administration".
export default function UserMenu() {
  const { t } = useTranslation('frame')
  const { user, logout } = useAuth()
  const { language, setLanguage } = useLanguage()
  const location = useLocation()
  const [openAt, setOpenAt] = useState<string | null>(null)
  const ref = useRef<HTMLDivElement>(null)
  const panelId = useId()

  // The menu belongs to one page: it closes by itself when the route changes
  const open = openAt === location.pathname + location.search

  useEffect(() => {
    if (!open) return
    const onDown = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOpenAt(null) }
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpenAt(null) }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('mousedown', onDown); document.removeEventListener('keydown', onKey) }
  }, [open])

  if (!user) return null
  const name = user.displayName || user.username
  const roleLabel = user.isAdmin ? t('user.roleAdmin') : t('user.roleUser')

  return (
    <div className={'cl-usergroup' + (open ? ' open' : '')} ref={ref} data-hint="user-menu">
      <button type="button" className="cl-usergroup-name" aria-expanded={open} aria-controls={panelId}
        onClick={() => setOpenAt(open ? null : location.pathname + location.search)}>
        <span className="cl-avatar" aria-hidden="true">{initials(name)}</span>
        <span className="cl-usergroup-text flex min-w-0 flex-col [line-height:1.2] to-900:hidden">
          <span className="cl-usergroup-display max-w-[160px] text-[0.85rem] text-text wrap-anywhere [font-weight:600] leicht:text-text leicht:[font-weight:600]">{name}</span>
          <span className="cl-usergroup-role text-[0.72rem] text-text-3">{roleLabel}</span>
        </span>
        <ChevronDown size={16} className="cl-usergroup-chevron" aria-hidden="true" />
      </button>
      <Tip label={t('user.logout')} side="bottom">
        <button type="button" className="cl-usergroup-logout" aria-label={t('user.logout')} onClick={() => { void logout() }}>
          <LogOut size={18} aria-hidden="true" />
        </button>
      </Tip>

      {open && (
        <div className="cl-usermenu" id={panelId}>
          <Link to="/profile" className="cl-usermenu-item" onClick={() => setOpenAt(null)}>
            <UserRound size={16} aria-hidden="true" />
            <span>{t('nav.settings')}</span>
          </Link>
          <div className="cl-usermenu-row flex flex-col gap-[0.375rem] p-[0.375rem_0.875rem_0.625rem]">
            <span className="cl-usermenu-label text-[0.72rem] text-text-3 [font-weight:600] [letter-spacing:0.02em]">{t('user.language')}</span>
            <Segmented
              ariaLabel={t('user.language')}
              size="sm"
              fullWidth
              value={language}
              onChange={(v: string) => setLanguage(v === 'de' ? 'de' : 'en')}
              options={[
                { value: 'de', label: 'DE' },
                { value: 'en', label: 'EN' },
              ]}
            />
          </div>
        </div>
      )}
    </div>
  )
}

function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return '?'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase()
}
