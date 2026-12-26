import { lazy, Suspense, useCallback, useMemo } from 'react'
import { useTranslation } from 'react-i18next'
import type { ChartTokens } from '../../components/charts/chartTokens'
import type { ChartTable } from '../../components/charts/EChart'
import type { ChartVariant } from '../../api/dashboardLayout'
import { fullName, type CategoryRow } from './categoryRows'
import { CategoryBars, LegendTable, type LegendRow } from './LegendTable'
import { pieOption, trendOption, type PieItem, type TrendPoint } from './chartOptions'
import { makeFormatters, money, percent } from './format'
import { EMPTY_CHART } from './txClasses'

// The chart library is a separate chunk: it is only fetched when a chart is actually shown.
const EChart = lazy(() => import('../../components/charts/EChart'))

// Chart row of the trend card (legend next to the chart, above it where the card is narrow: dashboard-page.css) and the legend column
const CHART_ROW = 'cl-dash-chart-row flex min-h-[220px] min-w-0 flex-auto items-stretch gap-5'
const LEGEND = 'cl-dash-legend flex min-w-0 flex-col justify-center gap-[0.625rem]'

function ChartFallback() {
  const { t } = useTranslation('dashboard')
  return (
    <div className="cl-chart cl-chart--loading relative flex min-h-[220px] min-w-0 flex-auto items-center justify-center" role="status">
      <span className="cl-spinner" aria-hidden />
      <span className="cl-sr-only">{t('chart.loading')}</span>
    </div>
  )
}

interface TrendProps {
  variant: ChartVariant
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

  const buildOption = useCallback(
    (tk: ChartTokens) => {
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
    [variant, points, incomeLabel, expenseLabel, totalIncome, totalExpenses, fmt],
  )

  const table: ChartTable = useMemo(
    () => ({
      caption: t('trend.title'),
      head: [t('trend.month'), incomeLabel, expenseLabel],
      rows: points.map((p) => [p.label, money(p.income), money(p.expenses)]),
    }),
    [points, incomeLabel, expenseLabel, t],
  )

  if (points.length === 0) return <EmptyChart text={t('trend.empty')} />

  const ariaLabel = t('trend.aria', { months: points.length, income: money(totalIncome), expenses: money(totalExpenses) })

  if (variant === 'donut') {
    const rows: LegendRow[] = [
      { key: 'income', name: incomeLabel, color: 'var(--c-income)', amount: totalIncome },
      { key: 'expenses', name: expenseLabel, color: 'var(--c-expense)', amount: totalExpenses },
    ]
    return (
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
    )
  }

  return (
    <div className={CHART_ROW}>
      <Suspense fallback={<ChartFallback />}>
        <EChart buildOption={buildOption} ariaLabel={ariaLabel} table={table} animate={animate} />
      </Suspense>
    </div>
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
  variant: ChartVariant
  /** Every booking under its most specific category, largest first (categoryRows). */
  rows: CategoryRow[]
  animate: boolean
}

/** Expenses by category: always the complete list. What does not fit scrolls inside the card (layout: dashboard-page.css). */
export function CategoryChart({ variant, rows, animate }: CategoryProps) {
  const { t, i18n } = useTranslation('dashboard')
  const fmt = useMemo(() => makeFormatters(i18n.language), [i18n.language])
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

  if (rows.length === 0) return <EmptyChart text={t('cat.empty')} />

  if (variant === 'bar') {
    return <div className="cl-dash-cats-list cl-dash-cats-list--bars cl-scroll"><CategoryBars rows={legendRows} /></div>
  }

  return (
    <div className="cl-dash-cats-pie" data-few={rows.length <= FEW || undefined}>
      <Suspense fallback={<ChartFallback />}>
        <EChart buildOption={buildOption} ariaLabel={t('cat.aria', { categories: rows.length, total: money(total) })} table={table} animate={animate} />
      </Suspense>
      <div className="cl-dash-cats-list cl-scroll"><LegendTable rows={legendRows} /></div>
    </div>
  )
}
