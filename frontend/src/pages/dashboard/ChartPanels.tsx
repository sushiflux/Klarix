import { lazy, Suspense, useCallback, useMemo, type CSSProperties, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import type { ChartTokens } from '../../components/charts/chartTokens'
import type { ChartSize, ChartTable } from '../../components/charts/EChart'
import type { CatVariant, TrendVariant } from '../../api/dashboardLayout'
import type { CategoryTrend } from '../../api/dashboard'
import { fullName, type CategoryRow } from './categoryRows'
import { CategoryBars, LegendTable, type LegendRow } from './LegendTable'
import { netOption, pieOption, savedOption, signed, trendOption, type PieItem, type TrendPoint } from './chartOptions'
import { makeFormatters, money, percent } from './format'
import { EMPTY_CHART } from './txClasses'
import { categoryLines, differences, runningTotal } from './series'
import CategoryColumns from './CategoryColumns'
import CategoryLinesChart from './CategoryLinesChart'
import ChartFallback from './ChartFallback'

// The chart library is a separate chunk: it is only fetched when a chart is actually shown.
const EChart = lazy(() => import('../../components/charts/EChart'))

// Chart row of the trend card (legend next to the chart, above it where the card is narrow: dashboard-page.css) and the legend column
const CHART_ROW = 'cl-dash-chart-row flex min-h-[220px] min-w-0 flex-auto items-stretch gap-5'
const LEGEND = 'cl-dash-legend flex min-w-0 flex-col justify-center gap-[0.625rem]'

// The room of the chosen view inside its card. Its height does not depend on the view (dashboard-page.css), so switching never
// changes the height of a card; what does not fit scrolls inside.
function View({ children, rows }: { children: ReactNode; rows?: number }) {
  return (
    <div className="cl-dash-view cl-scroll" style={rows === undefined ? undefined : ({ '--view-rows': rows } as CSSProperties)}>
      {children}
    </div>
  )
}

interface TrendProps {
  variant: TrendVariant
  points: TrendPoint[]
  animate: boolean
  /** Opens the list of income or expense transactions (donut legend rows). Absent: the rows are not clickable. */
  onOpenList?: (type: 'Income' | 'Expense') => void
}

export function TrendChart({ variant, points, animate, onOpenList }: TrendProps) {
  const { t, i18n } = useTranslation('dashboard')
  const fmt = useMemo(() => makeFormatters(i18n.language), [i18n.language])
  const incomeLabel = t('legend.income')
  const expenseLabel = t('legend.expenses')
  const totalIncome = points.reduce((s, p) => s + p.income, 0)
  const totalExpenses = points.reduce((s, p) => s + p.expenses, 0)

  const steps = useMemo(() => differences(points), [points])
  const totals = useMemo(() => runningTotal(steps), [steps])
  const running = variant === 'net' || variant === 'saved'

  const buildOption = useCallback(
    (tk: ChartTokens, size: ChartSize) => {
      const labels = points.map((p) => p.label)
      if (variant === 'net') return netOption(labels, steps, { net: t('variant.net') }, size, tk, fmt)
      if (variant === 'saved') return savedOption(labels, totals, steps, { start: t('trend.start'), saved: t('variant.saved'), step: t('variant.net') }, size, tk, fmt)
      if (variant === 'donut') {
        const items: PieItem[] = [
          { name: incomeLabel, color: tk.income, amount: totalIncome },
          { name: expenseLabel, color: tk.expense, amount: totalExpenses },
        ]
        return pieOption('donut', items, tk, fmt)
      }
      return trendOption(variant === 'area' ? 'area' : 'bar', points, { income: incomeLabel, expenses: expenseLabel }, tk, fmt)
    },
    // i18n.language: tooltip and axis texts are formatted when the option is built
    [variant, points, steps, totals, incomeLabel, expenseLabel, totalIncome, totalExpenses, fmt, t],
  )

  const table: ChartTable = useMemo(() => {
    const caption = t('trend.title')
    if (variant === 'net') {
      return { caption, head: [t('trend.month'), t('variant.net')], rows: points.map((p, i) => [p.label, signed(steps[i], money)]) }
    }
    if (variant === 'saved') {
      return {
        caption,
        head: [t('trend.month'), t('variant.net'), t('variant.saved')],
        rows: points.map((p, i) => [p.label, signed(steps[i], money), signed(totals[i], money)]),
      }
    }
    return { caption, head: [t('trend.month'), incomeLabel, expenseLabel], rows: points.map((p) => [p.label, money(p.income), money(p.expenses)]) }
  }, [variant, points, steps, totals, incomeLabel, expenseLabel, t])

  if (points.length === 0) return <View><EmptyChart text={t('trend.empty')} /></View>

  const end = signed(totals[totals.length - 1] ?? 0, money)
  const ariaLabel = running
    ? t(variant === 'net' ? 'trend.netAria' : 'trend.savedAria', { months: points.length, total: end })
    : t('trend.aria', { months: points.length, income: money(totalIncome), expenses: money(totalExpenses) })

  if (variant === 'donut') {
    const rows: LegendRow[] = [
      { key: 'income', name: incomeLabel, color: 'var(--c-income)', amount: totalIncome },
      { key: 'expenses', name: expenseLabel, color: 'var(--c-expense)', amount: totalExpenses },
    ]
    return (
      <View>
        <div className={CHART_ROW}>
          <div className={LEGEND}>
            <LegendTable
              rows={rows}
              onRowClick={onOpenList ? (row) => onOpenList(row.key === 'income' ? 'Income' : 'Expense') : undefined}
              rowLabel={(row) => t('trend.openList', { name: row.name })}
            />
          </div>
          <Suspense fallback={<ChartFallback />}>
            <EChart buildOption={buildOption} ariaLabel={ariaLabel} table={table} animate={animate} />
          </Suspense>
        </div>
      </View>
    )
  }

  const chart = (
    <div className={CHART_ROW}>
      <Suspense fallback={<ChartFallback />}>
        <EChart buildOption={buildOption} ariaLabel={ariaLabel} table={table} animate={animate} sized={running} />
      </Suspense>
    </div>
  )

  if (!running) return <View>{chart}</View>

  return (
    <View>
      <p className="cl-dash-view-note m-0 mb-1 text-sm text-text-3">{t(variant === 'net' ? 'trend.netNote' : 'trend.savedNote')}</p>
      {chart}
    </View>
  )
}

function EmptyChart({ text }: { text: string }) {
  return (
    <div className={EMPTY_CHART}>
      <span className="material-icons text-4xl text-text-4" aria-hidden>donut_large</span>
      {text}
    </div>
  )
}

/** Up to this many entries the legend needs little room and the chart takes the rest of the card */
const FEW = 6

interface CategoryProps {
  variant: CatVariant
  /** Every booking under its most specific category, largest first (categoryRows). */
  rows: CategoryRow[]
  /** The same categories over time; absent when the server is older than the page. */
  trend?: CategoryTrend
  animate: boolean
}

/** Expenses by category: always the complete list. What does not fit scrolls inside the card (layout: dashboard-page.css). */
export function CategoryChart({ variant, rows, trend, animate }: CategoryProps) {
  const { t, i18n } = useTranslation('dashboard')
  const fmt = useMemo(() => makeFormatters(i18n.language), [i18n.language])
  const lines = useMemo(() => categoryLines(trend), [trend])
  const legendRows: LegendRow[] = useMemo(() => rows.map((r) => ({ key: String(r.id), name: r.name, parent: r.parent, color: r.color, amount: r.amount })), [rows])

  const buildOption = useCallback(
    (tk: ChartTokens) => pieOption(variant === 'area' ? 'rose' : 'donut', rows, tk, fmt),
    // i18n.language: tooltip texts are formatted when the option is built
    [variant, rows, fmt],
  )

  const total = rows.reduce((s, r) => s + r.amount, 0)
  const table: ChartTable = useMemo(
    () => ({
      caption: t('cat.title'),
      head: [t('cat.category'), t('cat.amount'), t('cat.share')],
      rows: rows.map((r) => [fullName(r), money(r.amount), percent(total > 0 ? r.amount / total : 0, 1)]),
    }),
    [rows, total, t],
  )

  // As many rows as there are categories decide the height of the card where the cards are stacked, whatever the view
  const view = (content: ReactNode) => <View rows={rows.length}>{content}</View>

  if (rows.length === 0) return view(<EmptyChart text={t('cat.empty')} />)

  if (variant === 'bar') {
    return view(<div className="cl-dash-cats-list cl-dash-cats-list--bars cl-scroll"><CategoryBars rows={legendRows} /></div>)
  }

  if (variant === 'column') return view(<CategoryColumns rows={rows} />)

  if (variant === 'line') {
    if (!lines || lines.lines.length === 0) return view(<EmptyChart text={t('cat.noTrend')} />)
    return view(<CategoryLinesChart data={lines} animate={animate} />)
  }

  return view(
    <div className="cl-dash-cats-pie" data-few={rows.length <= FEW || undefined}>
      <Suspense fallback={<ChartFallback />}>
        <EChart buildOption={buildOption} ariaLabel={t('cat.aria', { categories: rows.length, total: money(total) })} table={table} animate={animate} />
      </Suspense>
      <div className="cl-dash-cats-list cl-scroll"><LegendTable rows={legendRows} /></div>
    </div>,
  )
}
