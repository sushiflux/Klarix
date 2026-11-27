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

// Next to a donut or rose chart: share, name and amount of each entry. The name wraps instead of being cut.
export function LegendTable({ rows, isClickable, onRowClick, rowLabel }: Props) {
  const total = rows.reduce((s, r) => s + r.amount, 0)
  const maxAmount = Math.max(...rows.map((r) => r.amount), 0)
  return (
    <ul className="cl-legend-table">
      {rows.map((r) => {
        const style = {
          '--row-color': r.color,
          '--row-bar': `${maxAmount > 0 ? (r.amount / maxAmount) * 100 : 0}%`,
        } as CSSProperties
        const content = (
          <>
            <span className="cl-legend-table-pct">{percent(total > 0 ? r.amount / total : 0)}</span>
            <span className="cl-legend-table-name">{r.name}</span>
            <span className="cl-legend-table-amount">{money(r.amount)}</span>
          </>
        )
        const clickable = !!onRowClick && (isClickable ? isClickable(r) : true)
        return (
          <li key={r.key} className="cl-legend-table-item">
            {clickable ? (
              <button type="button" className="cl-legend-table-row cl-legend-table-row--clickable" style={style} aria-label={rowLabel?.(r)} onClick={() => onRowClick(r)}>
                {content}
              </button>
            ) : (
              <div className="cl-legend-table-row" style={style}>{content}</div>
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
    <ul className="cl-catbar-chart" aria-label={t('cat.title')}>
      {rows.map((r) => {
        const barPct = maxAmount > 0 ? (r.amount / maxAmount) * 100 : 0
        const content = (
          <>
            <span className="cl-catbar-name">{r.name}</span>
            <span className="cl-catbar-track" aria-hidden>
              <span className="cl-catbar-fill" style={{ width: `${barPct}%`, background: r.color }} />
            </span>
            <span className="cl-catbar-value">
              {money(r.amount)} <span>{percent(total > 0 ? r.amount / total : 0, 1)}</span>
            </span>
          </>
        )
        const clickable = !!onRowClick && (isClickable ? isClickable(r) : true)
        return (
          <li key={r.key}>
            {clickable ? (
              <button type="button" className="cl-catbar-row cl-catbar-row--clickable" aria-label={rowLabel?.(r)} onClick={() => onRowClick(r)}>
                {content}
              </button>
            ) : (
              <div className="cl-catbar-row">{content}</div>
            )}
          </li>
        )
      })}
    </ul>
  )
}
