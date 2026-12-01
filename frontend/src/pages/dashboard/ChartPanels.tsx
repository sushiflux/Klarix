import { lazy, Suspense, useCallback, useMemo } from 'react'
import { useTranslation } from 'react-i18next'
import type { ChartTokens } from '../../components/charts/chartTokens'
import type { ChartTable } from '../../components/charts/EChart'
import type { ChartVariant } from '../../api/dashboardLayout'
import type { CategorySpendingRow } from '../../api/dashboard'
import { CategoryBars, LegendTable, type LegendRow } from './LegendTable'
import { pieOption, trendOption, type PieItem, type TrendPoint } from './chartOptions'
import { makeFormatters, money, percent } from './format'
import { EMPTY_CHART } from './txClasses'

// The chart library is a separate chunk: it is only fetched when a chart is actually shown.
const EChart = lazy(() => import('../../components/charts/EChart'))

// Chart row (legend next to the chart, stacked below 760 px) and the legend column
const CHART_ROW = 'cl-dash-chart-row flex min-h-[220px] min-w-0 flex-auto items-stretch gap-5 to-760:flex-col'
const LEGEND = 'cl-dash-legend flex min-w-0 flex-[0_1_300px] flex-col justify-center gap-[0.625rem] to-760:flex-none'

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
      <span className="material-icons text-[2rem] text-text-4" aria-hidden>donut_large</span>
      {text}
    </div>
  )
}

const TOP_N = 5

interface CategoryProps {
  variant: ChartVariant
  categories: CategorySpendingRow[]
  animate: boolean
  /** A category with sub-categories was chosen (legend row, bar or slice). */
  onOpenCategory: (id: number) => void
  onShowAll: () => void
}

export function CategoryChart({ variant, categories, animate, onOpenCategory, onShowAll }: CategoryProps) {
  const { t, i18n } = useTranslation('dashboard')
  const fmt = useMemo(() => makeFormatters(i18n.language), [i18n.language])

  const fullRows: LegendRow[] = useMemo(
    () => categories.map((c) => ({ key: String(c.id), id: c.id, name: c.name, color: c.color, amount: c.amount, children: c.children })),
    [categories],
  )
  // The table next to the chart shows the top five plus "Weitere" ("Sonstiges" is a real category users can create, so the word differs)
  const tableRows: LegendRow[] = useMemo(
    () =>
      fullRows.length <= TOP_N
        ? fullRows
        : [
            ...fullRows.slice(0, TOP_N),
            { key: 'more', name: t('cat.more', { n: fullRows.length - TOP_N }), color: 'var(--c-text-4)', amount: fullRows.slice(TOP_N).reduce((s, r) => s + r.amount, 0) },
          ],
    [fullRows, t],
  )
  const hasChildren = useCallback((row: LegendRow) => (row.children?.length ?? 0) > 0, [])
  const open = useCallback((row: LegendRow) => { if (row.id !== undefined && hasChildren(row)) onOpenCategory(row.id) }, [onOpenCategory, hasChildren])
  const rowLabel = useCallback((row: LegendRow) => t('cat.openSub', { name: row.name }), [t])

  const buildOption = useCallback(
    (tk: ChartTokens) => {
      const items: PieItem[] = fullRows.map((r) => ({ name: r.name, color: r.color, amount: r.amount }))
      return pieOption(variant === 'area' ? 'rose' : 'donut', items, tk, fmt, fullRows.map(hasChildren))
    },
    // i18n.language: tooltip texts are formatted when the option is built
    [variant, fullRows, hasChildren, fmt],
  )

  const total = fullRows.reduce((s, r) => s + r.amount, 0)
  const table: ChartTable = useMemo(
    () => ({
      caption: t('cat.title'),
      head: [t('cat.category'), t('cat.amount'), t('cat.share')],
      rows: fullRows.map((r) => [r.name, money(r.amount), percent(total > 0 ? r.amount / total : 0, 1)]),
    }),
    [fullRows, total, t],
  )

  if (fullRows.length === 0) return <EmptyChart text={t('cat.empty')} />

  if (variant === 'bar') {
    return (
      <div className="cl-dash-chart-row cl-dash-chart-row--list block min-h-[220px] min-w-0 flex-auto items-stretch gap-5 to-760:flex-col">
        <CategoryBars rows={fullRows} isClickable={hasChildren} onRowClick={open} rowLabel={rowLabel} />
      </div>
    )
  }

  const ariaLabel = t('cat.aria', { categories: fullRows.length, total: money(total) })
  return (
    <div className={CHART_ROW}>
      <div className={LEGEND}>
        <LegendTable rows={tableRows} isClickable={hasChildren} onRowClick={open} rowLabel={rowLabel} />
        {fullRows.length > TOP_N && (
          <button type="button" className="cl-btn cl-btn-ghost cl-dash-showall self-start" onClick={onShowAll}>
            {t('cat.showAll', { n: fullRows.length })}
          </button>
        )}
      </div>
      <Suspense fallback={<ChartFallback />}>
        <EChart
          buildOption={buildOption}
          ariaLabel={ariaLabel}
          table={table}
          animate={animate}
          onItemClick={(index) => { const row = fullRows[index]; if (row) open(row) }}
        />
      </Suspense>
    </div>
  )
}
