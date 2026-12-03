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
import DesktopFrameStrip from '../desktop/DesktopFrameStrip'

// Class strings used more than once (the page shell is shared by the loading state; the three units and the two dots repeat)
const PAGE = 'cl-cd flex min-h-[100vh] flex-col gap-6 p-[2.5rem_1.5rem_2rem] [background:var(--c-bg)]'
const HEAD = 'cl-cd-head flex flex-col items-center gap-3 text-center'
const UNIT = 'cl-cd-unit min-w-[72px] text-center'
const UNIT_VALUE = 'cl-cd-unit-value text-[2.2rem] text-heading [font-variant-numeric:tabular-nums] [font-weight:600] [letter-spacing:-0.03em] [line-height:1]'
const UNIT_LABEL = 'cl-cd-unit-label mt-[0.3rem] text-[0.7rem] text-text-3 uppercase [letter-spacing:0.1em]'
const DOT = 'cl-cd-dot self-center text-[1.5rem] text-text-4'
const NOTE_TEXT = 'cl-cd-note-text text-[0.95rem] text-text-2 wrap-anywhere whitespace-pre-wrap [line-height:1.6]'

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
    return <div className="cl-card cl-cd-note p-[1.25rem_1.5rem]"><div className={NOTE_TEXT}>{t('invalidDate', { date: item.date })}</div></div>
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
      <div className={HEAD}>
        {item.title && <h1 className="cl-cd-title m-0 text-[1.5rem] text-heading wrap-anywhere [font-weight:600] [letter-spacing:-0.02em]">{item.title}</h1>}
        <div className="cl-cd-sub text-[0.875rem] text-text-3">
          {d.past ? t('since') : t('until')}{' '}
          <strong className="text-text-2 [font-weight:600]">{formatDate(target, { day: '2-digit', month: 'long', year: 'numeric' })}</strong>
          {item.time && <> {t('atTime', { time: item.time })}</>}
        </div>
      </div>

      <div className="cl-cd-grid grid grid-cols-[1fr] items-stretch gap-5 from-900:grid-cols-[1fr_1fr]">
        <div className="cl-card cl-cd-main flex flex-col justify-center gap-3 p-[2rem_1.5rem] text-center" data-hint="countdown-main">
          <div className="cl-cd-units flex flex-wrap justify-center gap-6">
            <div className={UNIT}>
              <div className={UNIT_VALUE}>{formatNumber(d.years)}</div>
              <div className={UNIT_LABEL}>{t('unit.year', { count: d.years })}</div>
            </div>
            <div className={DOT} aria-hidden>·</div>
            <div className={UNIT}>
              <div className={UNIT_VALUE}>{formatNumber(d.months)}</div>
              <div className={UNIT_LABEL}>{t('unit.month', { count: d.months })}</div>
            </div>
            <div className={DOT} aria-hidden>·</div>
            <div className={UNIT}>
              <div className={UNIT_VALUE}>{formatNumber(d.days)}</div>
              <div className={UNIT_LABEL}>{t('unit.day', { count: d.days })}</div>
            </div>
          </div>
          <div className="cl-cd-caption text-[0.8rem] text-text-3">{d.past ? t('ago') : t('togo')}</div>
        </div>

        <div className="cl-card cl-cd-details p-[1.25rem_1.5rem]" data-hint="countdown-details">
          {rows.map(r => (
            <div className="cl-cd-row flex flex-wrap items-baseline justify-between gap-x-4 p-[0.5rem_0] [border-bottom:1px_solid_var(--c-border-l)] last:[border-bottom:none]" key={r.key}>
              <span className="cl-cd-row-label text-[0.8rem] text-text-3">{t(`rows.${r.key}.label`)}</span>
              <span className="cl-cd-row-value text-[1rem] text-text wrap-anywhere [font-variant-numeric:tabular-nums] [font-weight:600]">{formatNumber(r.total)} {t(`rows.${r.key}.unit`, { count: r.total })}</span>
            </div>
          ))}
        </div>

        {item.note && (
          <div className="cl-card cl-cd-note cl-cd-wide col-[1/-1] p-[1.25rem_1.5rem]">
            <div className="cl-cd-note-label mb-2 text-[0.72rem] text-text-3 uppercase [letter-spacing:0.08em]">{t('note')}</div>
            <div className={NOTE_TEXT}>{item.note}</div>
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
    <div className={PAGE + ' cl-cd--loading items-center justify-center'}>
      <DesktopFrameStrip />
      <div className="cl-spinner" />
    </div>
  )

  const parsedIndex = Number(selected)
  const current = Number.isInteger(parsedIndex) ? Math.min(Math.max(parsedIndex, 0), items.length - 1) : 0
  const options = items.map((it, i) => ({ value: String(i), label: it.title || t('entry', { n: i + 1 }) }))

  return (
    <div className={PAGE}>
      <DesktopFrameStrip />
      <div className={HEAD}>
        <div className="cl-cd-badge inline-flex h-[52px] w-[52px] items-center justify-center rounded-md text-on-primary [background:var(--c-primary)]" aria-hidden><Clock size={24} /></div>
      </div>

      {items.length > 1 && (
        <div className="cl-cd-select flex justify-center" data-hint="countdown-select">
          <Segmented ariaLabel={t('select')} value={String(current)} onChange={setSelected} options={options} />
        </div>
      )}

      {items[current] && <CountdownCard key={current} item={items[current]} />}

      <div className="cl-cd-actions flex justify-center">
        <button type="button" className="cl-btn cl-btn-primary" onClick={() => nav('/')} data-hint="countdown-continue">
          {t('continue')} <ArrowRight size={16} aria-hidden />
        </button>
      </div>
    </div>
  )
}
