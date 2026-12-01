import { useEffect, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CaretDown } from '@phosphor-icons/react'
import { getWhatsNewHistory, type WhatsNewArea, type WhatsNewContent, type WhatsNewEntry } from '../../api/whatsNew'
import { extractApiError } from '../../api/errors'
import DialogShell from '../dialogs/DialogShell'
import ErrorNotice from '../feedback/ErrorNotice'
import CategoryBadge from '../whatsnew/CategoryBadge'
import { renderInline } from '../whatsnew/richText'
import { useLanguage } from '../../hooks/useLanguage'
import { useUpdate } from './updateContext'

type Language = 'de' | 'en'

/** The UI language decides; an entry without text in that language falls back to the other one (as the "What's new" window does). */
function contentOf(entry: WhatsNewEntry, language: Language): WhatsNewContent | undefined {
  const other: Language = language === 'de' ? 'en' : 'de'
  const pick = (c?: WhatsNewContent) => (c && (c.areas.length > 0 || (c.adminAreas?.length ?? 0) > 0) ? c : undefined)
  return pick(entry.content[language]) ?? pick(entry.content[other])
}

function Area({ area }: { area: WhatsNewArea }) {
  if (area.lines.length === 0) return null
  return (
    <div className="cl-whatsnew-area">
      {area.name && <h4 className="cl-whatsnew-area-title">{area.name}</h4>}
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

/** One entry of the changelog grouped by product area (the shared category badges), admin lines in their own block. */
export function ChangeAreas({ entry }: { entry: WhatsNewEntry }) {
  const { t } = useTranslation('dialogs')
  const { language } = useLanguage()
  const content = contentOf(entry, language)
  if (!content) return <p className="cl-dialog-text">{t('whatsNew.empty')}</p>
  return (
    <div className="cl-update-changes">
      {content.areas.map((a, i) => <Area key={i} area={a} />)}
      {content.adminAreas && content.adminAreas.length > 0 && (
        <div className="cl-whatsnew-admin">
          <h4 className="cl-whatsnew-admin-title">{t('whatsNew.admins')}</h4>
          {content.adminAreas.map((a, i) => <Area key={i} area={a} />)}
        </div>
      )}
    </div>
  )
}

/**
 * "Alle Änderungen anzeigen": the complete changelog of the channel, newest first: the entries newer than the installed version (from the
 * release notes of the offer) followed by the shipped history. The newest entry starts unfolded. One dialog for both places that open
 * it: the update window and "What's new". `shippedOnly` (What's new): only the history that ships with the running version, also
 * for people who have no update state (everybody but administrators).
 */
export function AllChangesDialog({ open, onClose, shippedOnly = false }: { open: boolean; onClose: () => void; shippedOnly?: boolean }) {
  const { t } = useTranslation('dialogs')
  const { status, loadHistory } = useUpdate()
  const [history, setHistory] = useState<WhatsNewEntry[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [expanded, setExpanded] = useState(0)
  const offered = shippedOnly ? undefined : status?.latest?.entries

  useEffect(() => {
    if (!open) return
    let alive = true
    const load = shippedOnly ? () => getWhatsNewHistory(0).then((r) => r.entries) : loadHistory
    load().then((h) => { if (alive) { setHistory(h); setError(null) } }).catch((e) => { if (alive) setError(extractApiError(e)) })
    return () => { alive = false }
  }, [open, loadHistory, shippedOnly])

  const entries = useMemo(() => {
    const seen = new Set<string>()
    return [...(offered ?? []), ...(history ?? [])].filter((e) => (seen.has(e.version) ? false : (seen.add(e.version), true)))
  }, [offered, history])

  return (
    <DialogShell
      open={open}
      onClose={onClose}
      size="lg"
      className="cl-whatsnew cl-update-all"
      title={t('updates.allChanges.title')}
      footer={<button type="button" className="cl-btn cl-btn-primary" onClick={onClose}>{t('close')}</button>}
    >
      {error !== null && <ErrorNotice error={error} title={t('whatsNew.loadFailed')} />}
      {error === null && history === null && entries.length === 0 && <div className="cl-whatsnew-loading"><span className="cl-spinner" /></div>}
      {entries.map((entry, i) => (
        <section key={entry.version} className="cl-whatsnew-entry" data-open={expanded === i}>
          <button type="button" className="cl-whatsnew-entry-head" aria-expanded={expanded === i} onClick={() => setExpanded(expanded === i ? -1 : i)}>
            <span className="cl-whatsnew-entry-version">{entry.display}</span>
            <CaretDown size={16} aria-hidden className="cl-whatsnew-entry-caret" data-open={expanded === i} />
          </button>
          {expanded === i && <div className="cl-whatsnew-entry-body"><ChangeAreas entry={entry} /></div>}
        </section>
      ))}
    </DialogShell>
  )
}
