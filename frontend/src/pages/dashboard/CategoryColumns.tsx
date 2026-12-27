import { useEffect, useRef, useState, type CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import { readableColor } from '../../components/charts/contrast'
import { useChartTokens } from '../../components/charts/chartTokens'
import type { CategoryRow } from './categoryRows'
import { money, percent } from './format'

/**
 * The category amounts as vertical columns, plain HTML like the horizontal bars: amount and share above each column, the whole name
 * below (it wraps). With more columns than the card holds the chart scrolls sideways inside the card. Styles: dashboard-page.css.
 */
export default function CategoryColumns({ rows }: { rows: CategoryRow[] }) {
  const { t } = useTranslation('dashboard')
  const tk = useChartTokens()
  const scroller = useRef<HTMLDivElement>(null)
  const [overflows, setOverflows] = useState(false)
  const total = rows.reduce((s, r) => s + r.amount, 0)
  const max = Math.max(...rows.map((r) => r.amount), 0)

  useEffect(() => {
    const el = scroller.current
    if (!el || typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(() => setOverflows(el.scrollWidth > el.clientWidth + 1))
    observer.observe(el)
    if (el.firstElementChild) observer.observe(el.firstElementChild)
    return () => observer.disconnect()
  }, [rows.length])

  return (
    <div className="cl-dash-cols flex min-h-[18rem] min-w-0 flex-auto flex-col gap-1">
      <div ref={scroller} className="cl-dash-cols-scroll cl-scroll min-h-0 flex-auto" tabIndex={overflows ? 0 : undefined} role="group" aria-label={t('cat.columnsArea')}>
        <ul className="cl-colchart m-0 p-0 [list-style:none]" style={{ '--cols': rows.length } as CSSProperties} aria-label={t('cat.title')}>
          {rows.map((r) => {
            const height = `${max > 0 ? (Math.max(0, r.amount) / max) * 100 : 0}%`
            // A colour too close to the card gets an edge that can be seen; the fill stays the category's colour
            const edge = readableColor(r.color, tk.surface, tk.text)
            const style = { '--col-height': height, '--col-color': r.color, '--col-edge': edge } as CSSProperties
            return (
              <li key={r.id} className="cl-colchart-col" style={style}>
                <span className="cl-colchart-name min-w-0 pt-2 text-center text-sm leading-[1.3] wrap-anywhere text-text [font-weight:500]">
                  {r.name}
                  {r.parent && <span className="cl-cat-parent block text-text-3 [font-weight:400]">{r.parent}</span>}
                </span>
                <span className="cl-colchart-plot">
                  <span className="cl-colchart-area">
                    <span className="cl-colchart-value text-center text-sm leading-[1.3] whitespace-nowrap text-text [font-variant-numeric:tabular-nums] [font-weight:600]">
                      {money(r.amount)}
                      <span className="block text-text-3 [font-weight:400]">{percent(total > 0 ? r.amount / total : 0, 1)}</span>
                    </span>
                    <span className="cl-colchart-bar" aria-hidden />
                  </span>
                </span>
              </li>
            )
          })}
        </ul>
      </div>
      {overflows && <p className="cl-dash-cols-more m-0 text-center text-sm text-text-3">{t('cat.scrollMore', { n: rows.length })}</p>}
    </div>
  )
}
