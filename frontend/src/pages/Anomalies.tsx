import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ArrowRight, Sparkle, TrendDown, TrendUp } from '@phosphor-icons/react'
import * as anomaliesApi from '../api/anomalies'
import type { Anomaly } from '../api/anomalies'
import { useDevMode } from '../context/DevModeContext'
import { MOCK_ANOMALIES } from '../dev/mockData'
import { formatDate, formatNumber } from '../i18n/format'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { money } from './budget/amount'
import { composeAnomaly } from './anomalies/compose'

// Anomaly cards: a price increase of a subscription is shown in the warning colour, every other kind in the expense colour.
// The accent line (::before) stays CSS (pages/anomalies/anomalies-page.css).
const ICON_SPIKE = 'cl-an-icon inline-flex h-[40px] w-[40px] flex-none items-center justify-center rounded-sm text-expense [background:var(--c-expense-bg)]'
const ICON_INCREASE = 'cl-an-icon inline-flex h-[40px] w-[40px] flex-none items-center justify-center rounded-sm text-warning [background:var(--c-warning-bg)]'
const KIND_SPIKE = 'cl-an-kind mb-[0.2rem] text-[0.72rem] text-expense uppercase [font-weight:600] [letter-spacing:0.06em]'
const KIND_INCREASE = 'cl-an-kind mb-[0.2rem] text-[0.72rem] text-warning uppercase [font-weight:600] [letter-spacing:0.06em]'

// Title and description are composed in the UI language from the server's structured fields (fallback: the server's German text)
const percent = (n: number) => formatNumber(n, { maximumFractionDigits: 1 })
const month = (period: string) => formatDate(`${period}-01T12:00:00`, { month: 'long', year: 'numeric' })

const SCREEN_HINTS: ScreenHints = {
  screen: 'anomalies',
  steps: [
    { id: 'intro', target: 'anomalies-intro', titleKey: 'anomalies:hints.intro.title', bodyKey: 'anomalies:hints.intro.body' },
    { id: 'list', target: 'anomalies-list', titleKey: 'anomalies:hints.list.title', bodyKey: 'anomalies:hints.list.body' },
    { id: 'kind', target: 'anomalies-kind', titleKey: 'anomalies:hints.kind.title', bodyKey: 'anomalies:hints.kind.body' },
    { id: 'change', target: 'anomalies-change', titleKey: 'anomalies:hints.change.title', bodyKey: 'anomalies:hints.change.body' },
  ],
}

export default function Anomalies() {
  const { t } = useTranslation('anomalies')
  const { isMockActive } = useDevMode()
  useScreenHints(SCREEN_HINTS)

  const [loaded, setLoaded] = useState<Anomaly[] | null>(null)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [reloadKey, setReloadKey] = useState(0)

  useEffect(() => {
    if (isMockActive) return
    let alive = true
    anomaliesApi.getAll()
      .then((items) => { if (alive) { setLoaded(Array.isArray(items) ? items : []); setLoadError(null) } })
      .catch((err) => { if (alive) { setLoadError(err); setLoaded((prev) => prev ?? []) } })
    return () => { alive = false }
  }, [isMockActive, reloadKey])

  // The developer mock replaces the server data without touching state; "loading" is derived, not stored.
  const anomalies = isMockActive ? MOCK_ANOMALIES : (loaded ?? [])
  const loading = !isMockActive && loaded === null
  const retry = () => { setLoaded(null); setReloadKey((k) => k + 1) }

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div data-hint="anomalies-intro">
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">{t('subtitle')}</div>
        </div>
      </div>

      {loadError != null && !isMockActive && (
        <div className="cl-an-notice mb-5"><ErrorNotice error={loadError} title={t('errors.load')} onRetry={retry} /></div>
      )}

      {loading ? (
        <div className="cl-an-loading flex min-h-[300px] items-center justify-center"><div className="cl-spinner" role="status" aria-label={t('loading')} /></div>
      ) : anomalies.length === 0 ? (
        loadError != null && !isMockActive ? null : (
          <div className="cl-card cl-an-empty flex flex-col items-center gap-1 p-[3rem_1.5rem] text-center text-text-2" data-hint="anomalies-list">
            <Sparkle size={28} aria-hidden />
            <div className="cl-an-empty-title text-text [font-weight:600]">{t('empty.title')}</div>
            <div className="cl-an-empty-text max-w-[60ch] text-[0.85rem]">{t('empty.text')}</div>
          </div>
        )
      ) : (
        <ul className="cl-an-list m-0 flex flex-col gap-[0.875rem] p-0 [list-style:none]" data-hint="anomalies-list">
          {anomalies.map((a, i) => {
            const increase = a.type === 'SubscriptionPriceIncrease'
            const text = composeAnomaly(a, { t: (key, options) => t(key, { ...options }), money, percent, month })
            return (
              <li key={`${a.type}-${a.categoryId ?? 'x'}-${a.detectedAt}-${i}`} className="cl-card cl-an-item relative flex items-start gap-4 overflow-hidden p-[1.25rem_1.25rem_1.25rem_1.5rem]" data-kind={a.type}>
                <span className={increase ? ICON_INCREASE : ICON_SPIKE} aria-hidden>
                  {increase ? <TrendUp size={20} /> : <TrendDown size={20} />}
                </span>
                <div className="cl-an-body min-w-0 flex-1">
                  <div className={increase ? KIND_INCREASE : KIND_SPIKE} data-hint={i === 0 ? 'anomalies-kind' : undefined}>{t(increase ? 'kind.increase' : 'kind.spike')}</div>
                  <div className="cl-an-title mb-1 text-[0.95rem] text-text wrap-anywhere [font-weight:600]">{text.title}</div>
                  <div className="cl-an-text mb-2 text-[0.85rem] text-text-2 wrap-anywhere">{text.description}</div>
                  {a.oldAmount !== null && a.newAmount !== null && (
                    <div className="cl-an-change mb-2 inline-flex flex-wrap items-center gap-[0.35rem] text-[0.82rem] text-text [font-weight:600]" data-hint={i === 0 ? 'anomalies-change' : undefined}>
                      <span className="cl-an-change-old text-text-2 [font-weight:500]">{money(a.oldAmount)}</span>
                      <ArrowRight size={14} aria-hidden />
                      <span>{money(a.newAmount)}</span>
                      <span className="cl-sr-only">{t('change.sr', { old: money(a.oldAmount), now: money(a.newAmount) })}</span>
                    </div>
                  )}
                  <div className="cl-an-date text-[0.75rem] text-text-2">{t('detected', { date: formatDate(a.detectedAt, { day: '2-digit', month: 'long', year: 'numeric' }) })}</div>
                </div>
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}
