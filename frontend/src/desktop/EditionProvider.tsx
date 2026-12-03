import { useEffect, useState, type ReactNode } from 'react'
import { DESKTOP_DENIED_EVENT } from '../api/client'
import { loadVersion } from '../api/version'
import AccessDeniedPage from './AccessDeniedPage'
import { isHostAvailable, sendReady } from './bridge'
import { startWindowStateSync, setDesktopShell } from './shellState'
import { BOOT_LOADING, EditionContext, bootWithRetry, isInProgram, type BootState } from './editionState'
import { startAppearanceSync } from './appearanceSync'
import { scheduleReady } from './readySignal'
import { applyDesktopTexts } from '../i18n/desktopTexts'

/**
 * Boot gate of the app. It waits for GET /api/version (anonymous) and learns the edition from it, so the page never shows the UI of the
 * wrong edition for a moment: a browser (server edition) and the Windows program (desktop edition) run the same bundle.
 * - server: the children render as they always did (a failing version request falls back to this and leaves the message to ApiStatusGate;
 *   inside the program's window the request is repeated a few times first).
 * - desktop: <html data-shell="desktop">, the bridge to the host is switched on, the window state is followed, the theme goes to the
 *   host, and `shell.ready` tells the host to show the window.
 * - 403 desktop.access_denied (now or later, from any request): the access-denied page instead of the app.
 */
export default function EditionProvider({ children }: { children: ReactNode }) {
  const [boot, setBoot] = useState<BootState>(BOOT_LOADING)

  useEffect(() => {
    let alive = true
    void bootWithRetry(loadVersion, { hostAvailable: isHostAvailable(), alive: () => alive }).then((state) => {
      if (!alive) return
      if (state.status === 'ready' && state.info.desktop) applyDesktopTexts()
      setBoot(state)
    })
    const onDenied = (e: Event) => {
      const message = (e as CustomEvent<{ message?: string }>).detail?.message ?? ''
      setBoot({ status: 'denied', message })
    }
    window.addEventListener(DESKTOP_DENIED_EVENT, onDenied)
    return () => { alive = false; window.removeEventListener(DESKTOP_DENIED_EVENT, onDenied) }
  }, [])

  // Only the program answers "denied", but only its own window has the host object: a browser showing that page gets no window frame
  const inProgram = isInProgram(boot, isHostAvailable())

  useEffect(() => {
    if (!inProgram) return
    setDesktopShell(true)
    const stopState = startWindowStateSync()
    const stopAppearance = startAppearanceSync()
    // After the first paint of the final UI (right after the commit when the page is hidden): the host then shows the window instead of its loading view
    const cancelReady = scheduleReady(() => { sendReady() })
    return () => {
      cancelReady()
      stopState(); stopAppearance()
      setDesktopShell(false)
    }
  }, [inProgram])

  if (boot.status === 'loading') return <div className="cl-page-loading" aria-busy="true"><div className="cl-spinner" /></div>
  if (boot.status === 'denied') return <AccessDeniedPage message={boot.message} />
  return <EditionContext.Provider value={boot.info}>{children}</EditionContext.Provider>
}
