import { useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router'
import { useTranslation } from 'react-i18next'
import { ArrowRight, Clock } from 'lucide-react'
import { getCountdown, parseItems, type CountdownItem } from '../api/countdown'
import Segmented from '../components/controls/Segmented'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import { useUrlState } from '../hooks/useUrlState'
import { formatDate, formatNumber } from '../i18n/format'
import { useNow } from './goals/clock'
import '../styles/pages/countdown.css'

const SCREEN_HINTS: ScreenHints = {
  screen: 'countdown',
  steps: [
    { id: 'main', target: 'countdown-main', titleKey: 'countdown:hints.main.title', bodyKey: 'countdown:hints.main.body' },
    { id: 'details', target: 'countdown-details', titleKey: 'countdown:hints.details.title', bodyKey: 'countdown:hints.details.body' },
    { id: 'select', target: 'countdown-select', titleKey: 'countdown:hints.select.title', bodyKey: 'countdown:hints.select.body' },
    { id: 'continue', target: 'countdown-continue', titleKey: 'countdown:hints.continue.title', bodyKey: 'countdown:hints.continue.body' },
  ],
}

interface Delta {
  past: boolean
  years: number; months: number; days: number
  totalMonths: number; totalDays: number; totalHours: number
  totalMinutes: number; totalSeconds: number; totalMs: number
}

function calcDelta(target: Date, nowMs: number): Delta {
  const now = new Date(nowMs)
  const past = target <= now
  const a = past ? target : now
  const b = past ? now : target

  const totalMs = Math.abs(b.getTime() - a.getTime())
  const totalSeconds = Math.floor(totalMs / 1000)
  const totalMinutes = Math.floor(totalSeconds / 60)
  const totalHours = Math.floor(totalMinutes / 60)
  const totalDays = Math.floor(totalHours / 24)
  const totalMonths = (b.getFullYear() - a.getFullYear()) * 12 + (b.getMonth() - a.getMonth())

  let years = b.getFullYear() - a.getFullYear()
  let months = b.getMonth() - a.getMonth()
  let days = b.getDate() - a.getDate()
  if (days < 0) { months--; days += new Date(b.getFullYear(), b.getMonth(), 0).getDate() }
  if (months < 0) { years--; months += 12 }

  return { past, years, months, days, totalMonths, totalDays, totalHours, totalMinutes, totalSeconds, totalMs }
}

/** A date without a time means the start of that day in the local time zone (not UTC). */
function parseTarget(item: CountdownItem): Date {
  return new Date(item.time ? `${item.date}T${item.time}` : `${item.date}T00:00:00`)
}

function CountdownCard({ item }: { item: CountdownItem }) {
  const { t } = useTranslation('countdown')
  const nowMs = useNow()
  const target = useMemo(() => parseTarget(item), [item])

  if (Number.isNaN(target.getTime())) {
    return <div className="cl-card cl-cd-note"><div className="cl-cd-note-text">{t('invalidDate', { date: item.date })}</div></div>
  }

  const d = calcDelta(target, nowMs)
  const rows: { key: 'months' | 'days' | 'hours' | 'minutes' | 'seconds' | 'milliseconds'; total: number }[] = [
    { key: 'months', total: d.totalMonths },
    { key: 'days', total: d.totalDays },
    { key: 'hours', total: d.totalHours },
    { key: 'minutes', total: d.totalMinutes },
    { key: 'seconds', total: d.totalSeconds },
    { key: 'milliseconds', total: d.totalMs },
  ]

  return (
    <>
      <div className="cl-cd-head">
        {item.title && <h1 className="cl-cd-title">{item.title}</h1>}
        <div className="cl-cd-sub">
          {d.past ? t('since') : t('until')}{' '}
          <strong>{formatDate(target, { day: '2-digit', month: 'long', year: 'numeric' })}</strong>
          {item.time && <> {t('atTime', { time: item.time })}</>}
        </div>
      </div>

      <div className="cl-cd-grid">
        <div className="cl-card cl-cd-main" data-hint="countdown-main">
          <div className="cl-cd-units">
            <div className="cl-cd-unit">
              <div className="cl-cd-unit-value">{formatNumber(d.years)}</div>
              <div className="cl-cd-unit-label">{t('unit.year', { count: d.years })}</div>
            </div>
            <div className="cl-cd-dot" aria-hidden>·</div>
            <div className="cl-cd-unit">
              <div className="cl-cd-unit-value">{formatNumber(d.months)}</div>
              <div className="cl-cd-unit-label">{t('unit.month', { count: d.months })}</div>
            </div>
            <div className="cl-cd-dot" aria-hidden>·</div>
            <div className="cl-cd-unit">
              <div className="cl-cd-unit-value">{formatNumber(d.days)}</div>
              <div className="cl-cd-unit-label">{t('unit.day', { count: d.days })}</div>
            </div>
          </div>
          <div className="cl-cd-caption">{d.past ? t('ago') : t('togo')}</div>
        </div>

        <div className="cl-card cl-cd-details" data-hint="countdown-details">
          {rows.map(r => (
            <div className="cl-cd-row" key={r.key}>
              <span className="cl-cd-row-label">{t(`rows.${r.key}.label`)}</span>
              <span className="cl-cd-row-value">{formatNumber(r.total)} {t(`rows.${r.key}.unit`, { count: r.total })}</span>
            </div>
          ))}
        </div>

        {item.note && (
          <div className="cl-card cl-cd-note cl-cd-wide">
            <div className="cl-cd-note-label">{t('note')}</div>
            <div className="cl-cd-note-text">{item.note}</div>
          </div>
        )}
      </div>
    </>
  )
}

export default function Countdown() {
  const { t } = useTranslation('countdown')
  const nav = useNavigate()
  useScreenHints(SCREEN_HINTS)
  const [items, setItems] = useState<CountdownItem[]>([])
  const [loading, setLoading] = useState(true)
  // The selected entry lives in the URL (?item=2), so F5 keeps it
  const [selected, setSelected] = useUrlState('item', '0')

  useEffect(() => {
    getCountdown().then(c => {
      if (!c.enabled) { nav('/'); return }
      const parsed = parseItems(c.itemsJson)
      if (!parsed.length) { nav('/'); return }
      setItems(parsed)
    }).catch(() => nav('/')).finally(() => setLoading(false))
  }, [nav])

  if (loading) return (
    <div className="cl-cd cl-cd--loading">
      <div className="cl-spinner" />
    </div>
  )

  const parsedIndex = Number(selected)
  const current = Number.isInteger(parsedIndex) ? Math.min(Math.max(parsedIndex, 0), items.length - 1) : 0
  const options = items.map((it, i) => ({ value: String(i), label: it.title || t('entry', { n: i + 1 }) }))

  return (
    <div className="cl-cd">
      <div className="cl-cd-head">
        <div className="cl-cd-badge" aria-hidden><Clock size={24} /></div>
      </div>

      {items.length > 1 && (
        <div className="cl-cd-select" data-hint="countdown-select">
          <Segmented ariaLabel={t('select')} value={String(current)} onChange={setSelected} options={options} />
        </div>
      )}

      {items[current] && <CountdownCard key={current} item={items[current]} />}

      <div className="cl-cd-actions">
        <button type="button" className="cl-btn cl-btn-primary" onClick={() => nav('/')} data-hint="countdown-continue">
          {t('continue')} <ArrowRight size={16} aria-hidden />
        </button>
      </div>
    </div>
  )
}
