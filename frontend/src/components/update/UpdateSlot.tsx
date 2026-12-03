import { lazy, Suspense, useEffect } from 'react'
import { Link } from 'react-router'
import { useTranslation } from 'react-i18next'
import { Settings, Sparkles } from 'lucide-react'
import { useUrlParams } from '../../hooks/useUrlParams'
import { openWhatsNew } from '../whatsnew/openWhatsNew'
import UpdateSlotCard from './UpdateSlotCard'
import UpdateWindow from './UpdateWindow'
import DesktopRestartDialog from './DesktopRestartDialog'
import { RESTART_DIALOG } from './desktopRestart'
import { useDesktopActions } from './useDesktopActions'
import { useUpdate } from './updateContext'

const URL_DEFAULTS = { dialog: '' }
const DIALOG = 'update'

// The demo gallery (all states side by side) exists only in the dev server and in `--mode e2e` builds; in a shipped build the
// condition is a constant false and the import() is removed.
const Gallery = import.meta.env.DEV || import.meta.env.MODE === 'e2e' ? lazy(() => import('./UpdateDemoGallery')) : null

/**
 * The update slot for the page "Hilfe und Info": one card of fixed height in every state, the two links below it, and the update window
 * that opens from it (`?dialog=update`). Administrators only; for everybody else it renders nothing.
 */
export default function UpdateSlot() {
  const { t } = useTranslation('dialogs')
  const { ui, status, loaded, restartSeconds, unreachable, demo, check, desktop } = useUpdate()
  const [params, setParams] = useUrlParams(URL_DEFAULTS)
  const open = params.dialog === DIALOG
  const restartOpen = params.dialog === RESTART_DIALOG && (ui.state === 'ready' || ui.state === 'scheduled')
  const { restartNow, unschedule, retryDownload } = useDesktopActions()
  const galleryOn = demo && Gallery !== null && new URLSearchParams(window.location.search).get('updateDemo') === 'gallery'

  // A window URL without a window to show (nothing on offer any more) is cleaned up once the state is known
  const noWindow = loaded && !ui.hasWindow && ui.state !== 'checking'
  useEffect(() => {
    if (open && noWindow) setParams({ dialog: null })
  }, [open, noWindow, setParams])
  // The restart dialog without a package to install (F5 after the restart, the package is gone): back to the plain page
  const noPackage = loaded && ui.state !== 'ready' && ui.state !== 'scheduled' && !desktop.closing
  useEffect(() => {
    if (params.dialog === RESTART_DIALOG && noPackage) setParams({ dialog: null })
  }, [params.dialog, noPackage, setParams])

  // The main button of the card: the windows of the states, or the direct action of the program's package
  const onMain = () => {
    if (ui.main === 'restart') void restartNow()
    else if (ui.main === 'unschedule') void unschedule()
    else if (ui.main === 'retry') void retryDownload()
    else setParams({ dialog: DIALOG })
  }

  if (ui.state === 'hidden') return null

  return (
    <div className="cl-update-slot-wrap" data-hint="update-slot">
      {galleryOn && Gallery ? (
        <Suspense fallback={null}><Gallery /></Suspense>
      ) : (
        <>
          <UpdateSlotCard ui={ui} status={status} context={{ restartSeconds, unreachable }} onCheck={() => void check()} onMain={onMain} />
          <div className="cl-update-links">
            <button type="button" className="cl-update-link" onClick={() => openWhatsNew()} data-act="whats-new">
              <Sparkles size={16} aria-hidden /> {t('updates.showWhatsNew')}
            </button>
            <Link className="cl-update-link" to="/admin?tab=system" data-act="settings">
              <Settings size={16} aria-hidden /> {t('updates.settingsLink')}
            </Link>
          </div>
        </>
      )}
      <UpdateWindow open={open} onClose={() => setParams({ dialog: null })} />
      <DesktopRestartDialog open={restartOpen} onCancel={() => setParams({ dialog: DIALOG })} onDone={() => setParams({ dialog: null })} />
    </div>
  )
}
