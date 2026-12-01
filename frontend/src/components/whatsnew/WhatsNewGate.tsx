import { useCallback, useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import DialogShell from '../dialogs/DialogShell'
import ErrorNotice from '../feedback/ErrorNotice'
import { AllChangesDialog, ChangeAreas } from '../update/UpdateChanges'
import { OPEN_WHATS_NEW_EVENT } from './openWhatsNew'
import { getWhatsNew, getWhatsNewHistory, markWhatsNewSeen, type WhatsNewResponse } from '../../api/whatsNew'

// eslint-disable-next-line react-refresh/only-export-components
export { openWhatsNew } from './openWhatsNew'

/**
 * "What's new" window. Mount once inside the signed-in layout. It shows the entry of the version that runs now (the server sends nothing
 * else) and opens by itself when the server says so (autoOpen); one click, Esc or the backdrop closes it, then the server is told that the
 * version was seen. openWhatsNew() opens it on request. Whoever skipped versions finds the older entries behind "Alle Änderungen anzeigen",
 * the one shared dialog that the update window uses as well.
 */
export default function WhatsNewGate() {
  const { t } = useTranslation('dialogs')
  const [data, setData] = useState<WhatsNewResponse | null>(null)
  const [open, setOpen] = useState(false)
  const [auto, setAuto] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [allOpen, setAllOpen] = useState(false)

  // Automatic opening once per signed-in layout
  useEffect(() => {
    let alive = true
    getWhatsNew()
      .then((r) => {
        if (!alive || !r.autoOpen || r.entries.length === 0) return
        setData(r)
        setAuto(true)
        setOpen(true)
      })
      .catch(() => {
        /* silent background work: the window is a courtesy, not an action of the user */
      })
    return () => {
      alive = false
    }
  }, [])

  // Opened on request (version display): the newest entry of the changelog, which is the one of the running version
  const loadLatest = useCallback(async () => {
    setError(null)
    setAuto(false)
    setOpen(true)
    try {
      setData(await getWhatsNewHistory(1))
    } catch (e) {
      setError(e)
    }
  }, [])

  useEffect(() => {
    const handler = () => void loadLatest()
    window.addEventListener(OPEN_WHATS_NEW_EVENT, handler)
    return () => window.removeEventListener(OPEN_WHATS_NEW_EVENT, handler)
  }, [loadLatest])

  const close = () => {
    setOpen(false)
    if (auto) markWhatsNewSeen().catch(() => {})
    setAuto(false)
  }

  const entry = data?.entries[0]

  return (
    <>
      <DialogShell
        open={open}
        onClose={close}
        size="lg"
        className="cl-whatsnew"
        title={<>{t('whatsNew.title')}{data?.display ? <span className="cl-whatsnew-version"> {data.display}</span> : null}</>}
        footer={(
          <>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={() => setAllOpen(true)} data-act="all-changes">{t('updates.window.allChanges')}</button>
            <button type="button" className="cl-btn cl-btn-primary" onClick={close}>{t('whatsNew.close')}</button>
          </>
        )}
      >
        {error !== null && <ErrorNotice error={error} title={t('whatsNew.loadFailed')} onRetry={() => void loadLatest()} />}
        {error === null && data && !entry && <p className="cl-dialog-text">{t('whatsNew.empty')}</p>}
        {error === null && entry && (
          <section className="cl-whatsnew-entry cl-whatsnew-entry--flat" data-open="true">
            {entry.platforms && <p className="cl-whatsnew-entry-platforms">{entry.platforms}</p>}
            <div className="cl-whatsnew-entry-body"><ChangeAreas entry={entry} /></div>
          </section>
        )}
        {error === null && !data && <div className="cl-whatsnew-loading"><span className="cl-spinner" /></div>}
      </DialogShell>
      <AllChangesDialog open={allOpen} onClose={() => setAllOpen(false)} shippedOnly />
    </>
  )
}
