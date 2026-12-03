import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { LoaderCircle, Power, RotateCcw } from 'lucide-react'
import DialogShell from '../dialogs/DialogShell'
import ErrorNotice from '../feedback/ErrorNotice'
import LoadingButton from '../controls/LoadingButton'
import { useUpdate } from './updateContext'
import { confirmsRunningWork } from './desktopRestart'

interface Props {
  open: boolean
  /** Back to the update window ("Abbrechen", Esc, X). */
  onCancel: () => void
  /** The dialog is done (install on exit chosen): close everything. */
  onDone: () => void
}

/**
 * "Jetzt neu starten" with unsaved input: names what the restart would lose (the registered forms of this window and the server's own
 * list of running work) and offers "Beim Beenden installieren", "Abbrechen" (focus) and the destructive "Verwerfen und neu starten".
 * Its state is the URL (`?dialog=update-restart`): after F5 the registry is empty, so the dialog then says that no unsaved input is
 * known and offers the plain restart. The restart button first only asks the server; the server's list of running work (409) appears in
 * this dialog and the second click confirms it, so work that was never shown is never cancelled.
 */
export default function DesktopRestartDialog({ open, onCancel, onDone }: Props) {
  const { t } = useTranslation('dialogs')
  const { ui, desktop } = useUpdate()
  const cancelRef = useRef<HTMLButtonElement>(null)
  // The list is taken once when the dialog opens: typing behind the scrim is not possible, and the list must not shrink while it is read
  const [lost, setLost] = useState<string[]>([])
  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- a snapshot of the registry, taken when the dialog opens
    if (open) setLost(desktop.lostWork())
  }, [open]) // eslint-disable-line react-hooks/exhaustive-deps -- the snapshot is meant to be taken only on opening

  // A closed dialog forgets the server's list, so the next one asks the server again instead of showing (and confirming) old news
  const { clearServerWork } = desktop
  useEffect(() => { if (!open) clearServerWork() }, [open, clearServerWork])

  const server = desktop.serverWork
  const nothing = lost.length === 0 && !server
  const scheduled = ui.state === 'scheduled'
  const version = ui.desktop?.display ?? ui.desktop?.version ?? ui.version ?? ''

  const installOnExit = async () => {
    if ((await desktop.setApplyOnExit(true)) === 'done') onDone()
  }

  return (
    <DialogShell
      open={open}
      onClose={desktop.closing ? () => {} : onCancel}
      size="md"
      role="alertdialog"
      className="cl-update-restart"
      hideClose={desktop.closing}
      closeOnBackdrop={false}
      initialFocus={() => cancelRef.current}
      title={desktop.closing ? t('updates.restart.closing') : t('updates.restart.title')}
      footer={
        desktop.closing ? null : (
          <>
            {!scheduled && (
              <LoadingButton className="cl-btn cl-btn-ghost" loading={desktop.busy === 'schedule'} disabled={desktop.busy !== null} onClick={() => void installOnExit()} data-act="install-on-exit">
                <Power size={16} aria-hidden /> {t('updates.restart.installOnExit')}
              </LoadingButton>
            )}
            <button ref={cancelRef} type="button" className="cl-btn cl-btn-ghost" onClick={onCancel} disabled={desktop.busy === 'restart'} data-act="cancel">{t('updates.restart.cancel')}</button>
            <LoadingButton
              className={`cl-btn ${nothing ? 'cl-btn-primary' : 'cl-btn-danger'}`}
              loading={desktop.busy === 'restart'}
              disabled={desktop.busy !== null}
              onClick={() => void desktop.restart(confirmsRunningWork(server))}
              data-act="restart-confirm"
            >
              {nothing ? t('updates.window.restartNow') : <><RotateCcw size={16} aria-hidden /> {t('updates.restart.discard')}</>}
            </LoadingButton>
          </>
        )
      }
    >
      {desktop.closing ? (
        <div className="cl-update-reconnect" role="status">
          <LoaderCircle size={20} className="cl-spin" aria-hidden />
          <div>{t('updates.window.desktopReady')}</div>
        </div>
      ) : (
        <div className="cl-update-restart-body">
          <p>{t('updates.restart.text', { version })}</p>
          {lost.length > 0 && (
            <div data-part="window-work">
              <h3 className="cl-update-sub-h">{t('updates.restart.work')}</h3>
              <ul className="cl-update-lost">{lost.map((l) => <li key={l}>{l}</li>)}</ul>
            </div>
          )}
          {server && (
            <div data-part="server-work">
              <h3 className="cl-update-sub-h">{t('updates.restart.serverWork')}</h3>
              <p className="cl-update-note">{server}</p>
            </div>
          )}
          {nothing && <p className="cl-update-note">{t('updates.restart.none')}</p>}
          {!scheduled && <p className="cl-update-note">{t('updates.restart.note')}</p>}
          {desktop.error && <ErrorNotice error={desktop.error.error} title={t('updates.error.restartFailed')} />}
        </div>
      )}
    </DialogShell>
  )
}
