import type { CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import { money, percent } from './format'

export interface LegendRow {
  /** Stable key of the row (category id or a fixed word). */
  key: string
  name: string
  /** Quiet second line: the main category of a sub-category. */
  parent?: string
  color: string
  amount: number
}

// The row's colour line and share bar are pseudo-elements in pages/dashboard/dashboard-page.css, the columns of both lists too.
const LEGEND_ROW = 'cl-legend-table-row relative grid min-h-(--target) w-full grid-cols-[2.75rem_minmax(0,1fr)_auto] items-center gap-x-3 overflow-hidden rounded-sm p-[0.25rem_0.875rem_0.25rem_1rem] text-left text-text [background:var(--c-surface-2)] [border:0] [font:inherit]'
const NAME = 'min-w-0 [line-height:1.3] wrap-anywhere'
const PARENT = 'cl-cat-parent block text-sm text-text-3 [font-weight:400]'

// Small shares keep one digit, so a legend with many entries does not end in a column of "0 %"
const shareText = (amount: number, total: number) => {
  const share = total > 0 ? amount / total : 0
  return percent(share, share < 0.01 ? 1 : 0)
}
const barWidth = (amount: number, max: number) => `${max > 0 ? (Math.max(0, amount) / max) * 100 : 0}%`

interface LegendProps {
  rows: LegendRow[]
  /** Makes every row a button. Without it the rows are plain text and do not react to the pointer. */
  onRowClick?: (row: LegendRow) => void
  /** Names what a click does ("Alle Transaktionen „Einnahmen“ anzeigen"), used as the button's accessible name. */
  rowLabel?: (row: LegendRow) => string
}

// Next to a donut or rose chart: share, name and amount of each entry. The name wraps instead of being cut.
export function LegendTable({ rows, onRowClick, rowLabel }: LegendProps) {
  const total = rows.reduce((s, r) => s + r.amount, 0)
  const maxAmount = Math.max(...rows.map((r) => r.amount), 0)
  // At most this many columns side by side: a short legend stays one list instead of a single row across the card
  const cols = Math.max(1, Math.ceil(rows.length / 6))
  return (
    <ul className="cl-legend-table m-0 gap-[0.375rem_0.75rem] p-0 [list-style:none]" style={{ '--cols': cols } as CSSProperties}>
      {rows.map((r) => {
        const style = { '--row-color': r.color, '--row-bar': barWidth(r.amount, maxAmount) } as CSSProperties
        const content = (
          <>
            <span className="cl-legend-table-pct relative text-md [font-variant-numeric:tabular-nums] [font-weight:600]">{shareText(r.amount, total)}</span>
            <span className={'cl-legend-table-name relative text-md [font-weight:500] ' + NAME}>{r.name}{r.parent && <span className={PARENT}>{r.parent}</span>}</span>
            <span className="cl-legend-table-amount relative text-md whitespace-nowrap text-text-2 [font-variant-numeric:tabular-nums]">{money(r.amount)}</span>
          </>
        )
        return (
          <li key={r.key} className="cl-legend-table-item">
            {onRowClick ? (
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

// Category bars as plain HTML: name, bar, amount and share are always readable next to the bar, whatever its length. The rows are
// information, not controls. Few rows share the height of the card (thicker bars), many keep their compact height.
export function CategoryBars({ rows }: { rows: LegendRow[] }) {
  const { t } = useTranslation('dashboard')
  const total = rows.reduce((s, r) => s + r.amount, 0)
  const maxAmount = Math.max(...rows.map((r) => r.amount), 0)
  const cols = Math.max(1, Math.ceil(rows.length / 12))
  return (
    <ul className="cl-catbar-chart m-0 p-0 [list-style:none]" style={{ '--cols': cols, '--rows': rows.length } as CSSProperties} aria-label={t('cat.title')}>
      {rows.map((r) => (
        <li key={r.key} className="cl-catbar-row">
          <span className={'cl-catbar-name text-md text-text [font-weight:500] ' + NAME}>{r.name}{r.parent && <span className={PARENT}>{r.parent}</span>}</span>
          <span className="cl-catbar-track block overflow-hidden rounded-sm [background:var(--c-surface-2)]" aria-hidden>
            <span className="cl-catbar-fill block h-full rounded-sm" style={{ width: barWidth(r.amount, maxAmount), background: r.color }} />
          </span>
          <span className="cl-catbar-value text-right text-md whitespace-nowrap text-text [font-variant-numeric:tabular-nums] [font-weight:600]">
            {money(r.amount)} <span className="cl-catbar-share inline-block text-text-3 [font-weight:400]">{percent(total > 0 ? r.amount / total : 0, 1)}</span>
          </span>
        </li>
      ))}
    </ul>
  )
}
