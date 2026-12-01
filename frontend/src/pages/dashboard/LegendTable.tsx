import type { CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import { money, percent } from './format'

export interface LegendRow {
  /** Stable key of the row (category id or a fixed word). */
  key: string
  name: string
  color: string
  amount: number
  id?: number
  children?: { id: number; name: string; color: string; amount: number }[]
}

interface Props {
  rows: LegendRow[]
  /** Only rows for which this returns true are buttons; every other row is plain text and does not react to the pointer. */
  isClickable?: (row: LegendRow) => boolean
  onRowClick?: (row: LegendRow) => void
  /** Names what a click does ("Unterkategorien von Freizeit anzeigen"), used as the button's accessible name. */
  rowLabel?: (row: LegendRow) => string
}

// A legend row and a category bar row are a <button> when clickable, a <div> otherwise; the same layout for both. The legend
// row's colour line and share bar are pseudo-elements in pages/dashboard/dashboard-page.css.
const LEGEND_ROW = 'cl-legend-table-row relative grid min-h-[44px] w-full grid-cols-[3.25rem_minmax(0,1fr)_auto] items-center gap-x-3 overflow-hidden rounded-sm p-[0.5rem_0.875rem_0.5rem_1rem] text-left text-text [background:var(--c-surface-2)] [border:0] [font:inherit]'
const CATBAR_ROW = 'cl-catbar-row grid min-h-[40px] w-full grid-cols-[minmax(7rem,0.35fr)_minmax(0,1fr)_auto] items-center gap-x-4 rounded-sm p-[0.25rem_0.5rem] text-left text-text [background:transparent] [border:0] [font:inherit] to-560:grid-cols-[minmax(0,1fr)_auto] to-560:gap-y-1'

// Next to a donut or rose chart: share, name and amount of each entry. The name wraps instead of being cut.
export function LegendTable({ rows, isClickable, onRowClick, rowLabel }: Props) {
  const total = rows.reduce((s, r) => s + r.amount, 0)
  const maxAmount = Math.max(...rows.map((r) => r.amount), 0)
  return (
    <ul className="cl-legend-table m-0 flex flex-col gap-[0.375rem] p-0 [list-style:none]">
      {rows.map((r) => {
        const style = {
          '--row-color': r.color,
          '--row-bar': `${maxAmount > 0 ? (r.amount / maxAmount) * 100 : 0}%`,
        } as CSSProperties
        const content = (
          <>
            <span className="cl-legend-table-pct relative text-[0.95rem] [font-variant-numeric:tabular-nums] [font-weight:600]">{percent(total > 0 ? r.amount / total : 0)}</span>
            <span className="cl-legend-table-name relative min-w-0 text-[0.875rem] wrap-anywhere [font-weight:500]">{r.name}</span>
            <span className="cl-legend-table-amount relative text-[0.875rem] whitespace-nowrap text-text-2 [font-variant-numeric:tabular-nums]">{money(r.amount)}</span>
          </>
        )
        const clickable = !!onRowClick && (isClickable ? isClickable(r) : true)
        return (
          <li key={r.key} className="cl-legend-table-item">
            {clickable ? (
              <button type="button" className={LEGEND_ROW + ' cl-legend-table-row--clickable cursor-pointer hover:[background:color-mix(in_srgb,var(--c-text)_6%,var(--c-surface-2))]'} style={style} aria-label={rowLabel?.(r)} onClick={() => onRowClick(r)}>
                {content}
              </button>
            ) : (
              <div className={LEGEND_ROW} style={style}>{content}</div>
            )}
          </li>
        )
      })}
    </ul>
  )
}

// Category bars as plain HTML: name, bar, amount and share are always readable next to the bar, whatever its length.
export function CategoryBars({ rows, isClickable, onRowClick, rowLabel }: Props) {
  const { t } = useTranslation('dashboard')
  const total = rows.reduce((s, r) => s + r.amount, 0)
  const maxAmount = Math.max(...rows.map((r) => r.amount), 0)
  return (
    <ul className="cl-catbar-chart m-0 flex flex-col gap-1 p-0 [list-style:none]" aria-label={t('cat.title')}>
      {rows.map((r) => {
        const barPct = maxAmount > 0 ? (r.amount / maxAmount) * 100 : 0
        const content = (
          <>
            <span className="cl-catbar-name min-w-0 text-[0.875rem] text-text-2 wrap-anywhere [font-weight:500]">{r.name}</span>
            <span className="cl-catbar-track block h-[14px] overflow-hidden rounded-sm [background:var(--c-surface-2)] to-560:col-[1/-1] to-560:row-[2]" aria-hidden>
              <span className="cl-catbar-fill block h-full rounded-sm" style={{ width: `${barPct}%`, background: r.color }} />
            </span>
            <span className="cl-catbar-value text-[0.875rem] whitespace-nowrap text-text [font-variant-numeric:tabular-nums] [font-weight:600]">
              {money(r.amount)} <span className="ml-1 text-text-3 [font-weight:400]">{percent(total > 0 ? r.amount / total : 0, 1)}</span>
            </span>
          </>
        )
        const clickable = !!onRowClick && (isClickable ? isClickable(r) : true)
        return (
          <li key={r.key}>
            {clickable ? (
              <button type="button" className={CATBAR_ROW + ' cl-catbar-row--clickable cursor-pointer hover:[background:var(--c-surface-2)]'} aria-label={rowLabel?.(r)} onClick={() => onRowClick(r)}>
                {content}
              </button>
            ) : (
              <div className={CATBAR_ROW}>{content}</div>
            )}
          </li>
        )
      })}
    </ul>
  )
}
