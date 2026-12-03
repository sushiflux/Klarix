import { useCallback } from 'react'
import { useUrlParams } from '../../hooks/useUrlParams'
import { useUpdate } from './updateContext'
import { restartNeedsDialog, RESTART_DIALOG } from './desktopRestart'

const URL_DEFAULTS = { dialog: '' }
export const UPDATE_DIALOG = 'update'

/**
 * The buttons of the program's package (slot card and update window share them): "Jetzt neu starten" asks first only when something
 * unsaved is open in this window (the server may still refuse with its own list, which opens the same dialog), "Vormerkung aufheben"
 * and "Erneut versuchen" go straight through. A failure opens the update window, where its message is shown in full.
 */
export function useDesktopActions() {
  const { desktop } = useUpdate()
  const [, setParams] = useUrlParams(URL_DEFAULTS)

  const restartNow = useCallback(async () => {
    if (restartNeedsDialog(desktop.lostWork())) { setParams({ dialog: RESTART_DIALOG }); return }
    const result = await desktop.restart(false)
    if (result === 'running-work') setParams({ dialog: RESTART_DIALOG })
    else if (result === 'failed') setParams({ dialog: UPDATE_DIALOG })
    // 'cancelled': the password dialog was closed, nothing was sent and nothing is shown
  }, [desktop, setParams])

  const unschedule = useCallback(async () => {
    if ((await desktop.setApplyOnExit(false)) === 'failed') setParams({ dialog: UPDATE_DIALOG })
  }, [desktop, setParams])

  const retryDownload = useCallback(async () => {
    if (!(await desktop.retryDownload())) setParams({ dialog: UPDATE_DIALOG })
  }, [desktop, setParams])

  return { restartNow, unschedule, retryDownload }
}
