import { useCallback, useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CaretDown } from '@phosphor-icons/react'
import DialogShell from '../dialogs/DialogShell'
import ErrorNotice from '../feedback/ErrorNotice'
import CategoryBadge from './CategoryBadge'
import { renderInline } from './richText'
import { OPEN_WHATS_NEW_EVENT } from './openWhatsNew'
import { getWhatsNew, getWhatsNewHistory, markWhatsNewSeen, type WhatsNewArea, type WhatsNewContent, type WhatsNewEntry, type WhatsNewResponse } from '../../api/whatsNew'
import { useLanguage } from '../../hooks/useLanguage'

// eslint-disable-next-line react-refresh/only-export-components
export { openWhatsNew } from './openWhatsNew'

/**
 * "What's new" window. Mount once inside the signed-in layout. It opens by itself when the server says so (autoOpen); one click, Esc or
 * the backdrop closes it, then the server is told that the version was seen. openWhatsNew() opens the history on request.
 */
export default function WhatsNewGate() {
  const { t } = useTranslation('dialogs')
  const { language } = useLanguage()
  const [data, setData] = useState<WhatsNewResponse | null>(null)
  const [open, setOpen] = useState(false)
  const [auto, setAuto] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [expanded, setExpanded] = useState(0)

  // Automatic opening once per signed-in layout
  useEffect(() => {
    let alive = true
    getWhatsNew()
      .then((r) => {
        if (!alive || !r.autoOpen || r.entries.length === 0) return
        setData(r)
        setAuto(true)
        setExpanded(0)
        setOpen(true)
      })
      .catch(() => {
        /* silent background work: the window is a courtesy, not an action of the user */
      })
    return () => {
      alive = false
    }
  }, [])

  // Opened on request (version display)
  const loadHistory = useCallback(async () => {
    setError(null)
    setAuto(false)
    setExpanded(0)
    setOpen(true)
    try {
      setData(await getWhatsNewHistory(20))
    } catch (e) {
      setError(e)
    }
  }, [])

  useEffect(() => {
    const handler = () => void loadHistory()
    window.addEventListener(OPEN_WHATS_NEW_EVENT, handler)
    return () => window.removeEventListener(OPEN_WHATS_NEW_EVENT, handler)
  }, [loadHistory])

  const close = () => {
    setOpen(false)
    if (auto) markWhatsNewSeen().catch(() => {})
    setAuto(false)
  }

  return (
    <DialogShell
      open={open}
      onClose={close}
      size="lg"
      className="cl-whatsnew"
      title={<>{t('whatsNew.title')}{data?.display ? <span className="cl-whatsnew-version"> {data.display}</span> : null}</>}
      footer={<button type="button" className="cl-btn cl-btn-primary" onClick={close}>{t('whatsNew.close')}</button>}
    >
      {error !== null && <ErrorNotice error={error} title={t('whatsNew.loadFailed')} onRetry={() => void loadHistory()} />}
      {error === null && data && data.entries.length === 0 && <p className="cl-dialog-text">{t('whatsNew.empty')}</p>}
      {error === null && data && data.entries.map((entry, i) => (
        <Entry key={entry.version} entry={entry} language={language} open={expanded === i} onToggle={() => setExpanded(expanded === i ? -1 : i)} />
      ))}
      {error === null && !data && <div className="cl-whatsnew-loading"><span className="cl-spinner" /></div>}
    </DialogShell>
  )
}

function Entry({ entry, language, open, onToggle }: { entry: WhatsNewEntry; language: 'de' | 'en'; open: boolean; onToggle: () => void }) {
  const { t } = useTranslation('dialogs')
  // The UI language decides; an entry without text in that language falls back to the other one
  const other = language === 'de' ? 'en' : 'de'
  const pick = (c?: WhatsNewContent) => (c && (c.areas.length > 0 || (c.adminAreas?.length ?? 0) > 0) ? c : undefined)
  const content = pick(entry.content[language]) ?? pick(entry.content[other])

  return (
    <section className="cl-whatsnew-entry" data-open={open}>
      <button type="button" className="cl-whatsnew-entry-head" aria-expanded={open} onClick={onToggle}>
        <span className="cl-whatsnew-entry-version">{entry.display}</span>
        {entry.platforms && <span className="cl-whatsnew-entry-platforms">{entry.platforms}</span>}
        <CaretDown size={16} aria-hidden className="cl-whatsnew-entry-caret" data-open={open} />
      </button>
      {open && content && (
        <div className="cl-whatsnew-entry-body">
          {content.areas.map((a, i) => <Area key={i} area={a} />)}
          {content.adminAreas && content.adminAreas.length > 0 && (
            <div className="cl-whatsnew-admin">
              <h3 className="cl-whatsnew-admin-title">{t('whatsNew.admins')}</h3>
              {content.adminAreas.map((a, i) => <Area key={i} area={a} />)}
            </div>
          )}
        </div>
      )}
    </section>
  )
}

function Area({ area }: { area: WhatsNewArea }) {
  if (area.lines.length === 0) return null
  return (
    <div className="cl-whatsnew-area">
      {area.name && <h3 className="cl-whatsnew-area-title">{area.name}</h3>}
      <ul className="cl-whatsnew-lines">
        {area.lines.map((l, i) => (
          <li key={i} className="cl-whatsnew-line">
            {l.maintenance ? <span className="cl-whatsnew-emoji" aria-hidden>{l.emoji}</span> : <CategoryBadge category={l.category} />}
            <span className="cl-whatsnew-text">{renderInline(l.text)}</span>
          </li>
        ))}
      </ul>
    </div>
  )
}
