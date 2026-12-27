import { lazy, Suspense, useCallback, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { readableColor } from '../../components/charts/contrast'
import { useChartTokens, type ChartTokens } from '../../components/charts/chartTokens'
import type { ChartTable } from '../../components/charts/EChart'
import { categoryLineOption, CROSS_PATH, LINE_STYLES, type LineStyle, type ShownLine } from './chartOptions'
import { makeFormatters, money } from './format'
import { LINE_LIMIT, sharedNames, type CategoryLines } from './series'
import ChartFallback from './ChartFallback'

const EChart = lazy(() => import('../../components/charts/EChart'))

// Sample of a line in the legend: the same stroke and symbol as in the chart
function Sample({ style, color }: { style: LineStyle; color: string }) {
  const marker = { fill: style.hollow ? 'var(--c-surface)' : color, stroke: color, strokeWidth: style.hollow ? 2 : 0 }
  return (
    <svg className="cl-dash-line-sample flex-none" width="34" height="14" viewBox="0 0 34 14" aria-hidden focusable="false">
      <line x1="0" y1="7" x2="34" y2="7" stroke={color} strokeWidth="2" strokeDasharray={style.dash.join(' ') || undefined} />
      {style.symbol === 'circle' && <circle cx="17" cy="7" r="4.5" {...marker} />}
      {style.symbol === 'rect' && <rect x="12.5" y="2.5" width="9" height="9" {...marker} />}
      {style.symbol === 'triangle' && <path d="M17 1.5 L22.5 11.5 L11.5 11.5 Z" {...marker} />}
      {style.symbol === 'diamond' && <path d="M17 1 L23 7 L17 13 L11 7 Z" {...marker} />}
      {style.symbol === 'cross' && <path d={CROSS_PATH} transform="translate(17 7) scale(5.5)" fill={color} />}
    </svg>
  )
}

/** One line per category over the period, with a legend that switches single lines on and off. */
export default function CategoryLinesChart({ data, animate }: { data: CategoryLines; animate: boolean }) {
  const { t, i18n } = useTranslation('dashboard')
  const fmt = useMemo(() => makeFormatters(i18n.language), [i18n.language])
  const tk = useChartTokens()
  const [hidden, setHidden] = useState<ReadonlySet<string>>(new Set())

  const lines: ShownLine[] = useMemo(() => {
    const shared = sharedNames(data.lines)
    return data.lines.map((l, i) => ({
      ...l,
      label: l.key === 'others' ? t('cat.others') : shared.has(l.name) && l.parent ? `${l.name} (${l.parent})` : l.name,
      stroke: l.color ? readableColor(l.color, tk.surface, tk.text) : tk.text3,
      style: LINE_STYLES[l.key === 'others' ? LINE_LIMIT : i],
    }))
  }, [data, tk, t])

  const visible = useMemo(() => lines.filter((l) => !hidden.has(l.key)), [lines, hidden])
  const buildOption = useCallback(
    (tokens: ChartTokens) => categoryLineOption(data.labels, visible, tokens, fmt),
    [data.labels, visible, fmt],
  )

  const table: ChartTable = useMemo(
    () => ({
      caption: t('cat.title'),
      head: [t('trend.month'), ...lines.map((l) => l.label)],
      rows: data.labels.map((label, i) => [label, ...lines.map((l) => money(l.amounts[i]))]),
    }),
    [data.labels, lines, t],
  )

  const toggle = (key: string) =>
    setHidden((old) => {
      const next = new Set(old)
      if (!next.delete(key)) next.add(key)
      return next
    })

  const total = lines.reduce((s, l) => s + l.total, 0)

  return (
    <div className="cl-dash-lines flex min-h-0 flex-auto flex-col gap-1">
      <div className="cl-dash-line-legend flex flex-wrap justify-center gap-x-1" role="group" aria-label={t('cat.lineToggles')}>
        {lines.map((l) => (
          <button key={l.key} type="button" className="cl-dash-line-toggle" aria-pressed={!hidden.has(l.key)} onClick={() => toggle(l.key)}>
            <Sample style={l.style} color={hidden.has(l.key) ? 'var(--c-border-strong)' : l.stroke} />
            <span className="cl-dash-line-name min-w-0 wrap-anywhere">
              {l.label}
            </span>
          </button>
        ))}
      </div>
      {data.labels.length === 1 && <p className="cl-dash-view-note m-0 text-center text-sm text-text-3">{t('cat.oneBucket')}</p>}
      <div className="cl-dash-lines-plot relative flex min-h-[15rem] flex-auto">
        <Suspense fallback={<ChartFallback />}>
          <EChart buildOption={buildOption} ariaLabel={t('cat.lineAria', { categories: lines.length, periods: data.labels.length, total: money(total) })} table={table} animate={animate} />
        </Suspense>
        {visible.length === 0 && (
          <p className="cl-dash-lines-none pointer-events-none absolute inset-0 m-0 grid place-items-center text-sm text-text-3">{t('cat.allHidden')}</p>
        )}
      </div>
    </div>
  )
}
