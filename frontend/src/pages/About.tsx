import { useEffect, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ExternalLink, Scale, Sparkles } from 'lucide-react'
import { getLicenses } from '../api/about'
import { useVersion } from '../api/version'
import { useUrlState } from '../hooks/useUrlState'
import { openWhatsNew } from '../components/whatsnew/openWhatsNew'
import { renderInline } from '../components/whatsnew/richText'
import CreditLine from '../components/brand/CreditLine'
import VersionLabel from '../components/brand/VersionLabel'
import { LogoMark } from '../components/brand/Logo'
import ErrorNotice from '../components/feedback/ErrorNotice'
import CopyButton from '../components/feedback/CopyButton'
import { APP_NAME, APP_REPOSITORY } from '../constants'

// ── Licence list: the server sends THIRD-PARTY-NOTICES.md; it is shown as readable text, one expandable row per component ──

interface LicenseComponent { kind: 'component'; name: string; licence: string; meta: string[]; text: string }
type LicenseBlock =
  | { kind: 'heading'; text: string }
  | { kind: 'paragraph'; text: string }
  | { kind: 'list'; items: string[] }
  | { kind: 'table'; rows: string[][] }
  | LicenseComponent

const stripTicks = (v: string) => v.replace(/`/g, '').trim()
const FENCE = '```'

function parseLicenses(markdown: string): LicenseBlock[] {
  const blocks: LicenseBlock[] = []
  const lines = markdown.split(/\r?\n/)
  let list: string[] = []
  let table: string[][] = []
  let para: string[] = []
  const flush = () => {
    if (list.length) blocks.push({ kind: 'list', items: list })
    if (table.length) blocks.push({ kind: 'table', rows: table })
    if (para.length) blocks.push({ kind: 'paragraph', text: para.join(' ') })
    list = []; table = []; para = []
  }
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i].trimEnd()
    const component = /^### (.+)$/.exec(line)
    if (component) {
      flush()
      const c: LicenseComponent = { kind: 'component', name: component[1], licence: '', meta: [], text: '' }
      for (i += 1; i < lines.length; i++) {
        const l = lines[i].trimEnd()
        if (/^#{1,3} /.test(l)) { i -= 1; break }
        if (l.startsWith(FENCE)) {
          const body: string[] = []
          for (i += 1; i < lines.length && !lines[i].startsWith(FENCE); i++) body.push(lines[i])
          c.text = body.join('\n').trim()
          continue
        }
        const meta = /^- ([^:]+): (.*)$/.exec(l)
        if (meta) {
          if (/^licen[cs]e$/i.test(meta[1])) c.licence = stripTicks(meta[2])
          else c.meta.push(meta[1] + ': ' + stripTicks(meta[2]))
        }
      }
      blocks.push(c)
      continue
    }
    const heading = /^#{1,2} (.+)$/.exec(line)
    if (heading) { flush(); blocks.push({ kind: 'heading', text: heading[1] }); continue }
    if (line.startsWith('|')) {
      if (list.length || para.length) flush()
      if (!/^\|[-\s|]+\|$/.test(line)) table.push(line.split('|').slice(1, -1).map(c => c.trim()))
      continue
    }
    const bullet = /^- (.*)$/.exec(line)
    if (bullet) { if (para.length || table.length) flush(); list.push(bullet[1]); continue }
    if (!line.trim()) { flush(); continue }
    para.push(line.trim())
  }
  flush()
  return blocks
}

function LicenseRow({ c }: { c: LicenseComponent }) {
  // The licence text is only put into the page while its row is open (the full list is large)
  const [open, setOpen] = useState(false)
  return (
    <details className="cl-lic" onToggle={e => setOpen((e.currentTarget as HTMLDetailsElement).open)}>
      <summary className="cl-lic-sum">
        <span className="cl-lic-name">{c.name}</span>
        {c.licence && <span className="cl-badge cl-lic-badge">{c.licence}</span>}
      </summary>
      {open && (
        <div className="cl-lic-body">
          {c.meta.length > 0 && <ul className="cl-lic-meta">{c.meta.map((m, i) => <li key={i}>{m}</li>)}</ul>}
          {c.text && <pre className="cl-lic-pre cl-scroll" tabIndex={0}>{c.text}</pre>}
        </div>
      )}
    </details>
  )
}

function LicenseList({ markdown }: { markdown: string }) {
  const blocks = useMemo(() => parseLicenses(markdown), [markdown])
  return (
    <div className="cl-lic-list cl-scroll">
      {blocks.map((b, i) => {
        if (b.kind === 'heading') return <h3 key={i} className="cl-lic-heading">{b.text}</h3>
        if (b.kind === 'paragraph') return <p key={i} className="cl-lic-p">{renderInline(b.text)}</p>
        if (b.kind === 'list') return <ul key={i} className="cl-lic-ul">{b.items.map((it, j) => <li key={j}>{renderInline(it)}</li>)}</ul>
        if (b.kind === 'table') {
          const [head, ...rows] = b.rows
          return (
            <div key={i} className="cl-table-scroll">
              <table className="cl-lic-table">
                <thead><tr>{head.map((h, j) => <th key={j}>{h}</th>)}</tr></thead>
                <tbody>{rows.map((r, j) => <tr key={j}>{r.map((c, k) => <td key={k}>{c}</td>)}</tr>)}</tbody>
              </table>
            </div>
          )
        }
        return <LicenseRow key={i} c={b} />
      })}
    </div>
  )
}

// "About Klarix" for every signed-in user: version with channel symbol, link to "What's new", credit line, third-party licences.
// No copyright notice anywhere in the UI. Whether the licence list is open lives in the URL (?licenses=1), so F5 keeps it.
export default function About() {
  const { t } = useTranslation('frame')
  const version = useVersion()
  const [licensesParam, setLicensesParam] = useUrlState('licenses', '0')
  const open = licensesParam === '1'
  const [text, setText] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)

  useEffect(() => {
    if (!open || text !== null) return
    let alive = true
    getLicenses().then(v => { if (alive) setText(v) }).catch(e => { if (alive) setError(e) })
    return () => { alive = false }
  }, [open, text])

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title">{t('about.title', { app: APP_NAME })}</h1>
          <div className="cl-page-sub">{t('about.sub')}</div>
        </div>
      </div>

      <div className="cl-about-grid">
        <section className="cl-card cl-card-pad cl-about-card" aria-labelledby="about-version">
          <div className="cl-about-brand">
            <LogoMark size={44} />
            <div>
              <div className="cl-about-name">{APP_NAME}</div>
              <div className="cl-about-desc">{t('about.description')}</div>
            </div>
          </div>
          <h2 id="about-version" className="cl-about-h">{t('about.version')}</h2>
          <div className="cl-about-version"><VersionLabel badge /></div>
          <div className="cl-about-actions">
            <button type="button" className="cl-btn cl-btn-ghost" onClick={() => openWhatsNew()} disabled={!version}>
              <Sparkles size={15} aria-hidden="true" /> {t('about.whatsNew')}
            </button>
            <a className="cl-btn cl-btn-ghost" href={APP_REPOSITORY} target="_blank" rel="noopener noreferrer">
              <ExternalLink size={15} aria-hidden="true" /> {t('about.repository')}
            </a>
          </div>
        </section>

        <section className="cl-card cl-card-pad cl-about-card" aria-labelledby="about-credit">
          <h2 id="about-credit" className="cl-about-h">{t('about.madeBy')}</h2>
          <p className="cl-readable cl-about-text">{t('about.madeByText')}</p>
          <div className="cl-about-credit"><CreditLine /></div>
        </section>
      </div>

      <section className="cl-card cl-card-pad cl-about-licenses" aria-labelledby="about-licenses">
        <div className="cl-about-licenses-head">
          <h2 id="about-licenses" className="cl-about-h"><Scale size={16} aria-hidden="true" /> {t('about.licenses')}</h2>
          <div className="cl-about-licenses-actions">
            {open && text !== null && <CopyButton text={text} />}
            <button type="button" className="cl-btn cl-btn-ghost" aria-expanded={open} onClick={() => setLicensesParam(open ? '0' : '1')}>
              {open ? t('about.hideLicenses') : t('about.showLicenses')}
            </button>
          </div>
        </div>
        <p className="cl-readable cl-about-text">{t('about.licensesText')}</p>
        {open && (
          <div className="cl-about-licenses-body">
            {error != null ? <ErrorNotice error={error} title={t('about.licensesFailed')} /> : text === null
              ? <div className="cl-about-loading"><span className="cl-spinner" /></div>
              : <LicenseList markdown={text} />}
          </div>
        )}
      </section>
    </div>
  )
}
