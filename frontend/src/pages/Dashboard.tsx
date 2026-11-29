import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { CalendarBlank } from '@phosphor-icons/react'
import StatCard, { type StatTone } from '../components/shared/StatCard'
import Segmented from '../components/controls/Segmented'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import { useAuth } from '../context/AuthContext'
import { useDevMode } from '../context/DevModeContext'
import { MOCK_DASHBOARD_DATA, MOCK_DEBTS } from '../dev/mockData'
import { setAnalyticsPeriod, setChartVariants, type ChartVariant } from '../api/dashboardLayout'
import type { DashboardData } from '../api/dashboard'
import AccountBar from './dashboard/AccountBar'
import EmptyState from './dashboard/EmptyState'
import RecentCard from './dashboard/RecentCard'
import { CategoryChart, TrendChart } from './dashboard/ChartPanels'
import { BalanceDialog, CategoryListDialog, RangeDialog, TxListDialog } from './dashboard/Dialogs'
import type { LegendRow } from './dashboard/LegendTable'
import BalanceSub from './dashboard/BalanceSub'
import { balanceLines, computeBalances, loadIncluded, reservedBalanceLines, saveIncluded } from './dashboard/balance'
import { dayPart, fullDate, longDate, money, monthYear, percent } from './dashboard/format'
import { useDashboardBase, useDashboardData, type DashboardQuery } from './dashboard/useDashboardData'
import { PERIOD_MONTHS, useDashboardUrl } from './dashboard/useDashboardUrl'
import { useQuickSync } from './dashboard/useQuickSync'
import { useAccountSelection } from '../hooks/useAccountSelection'
import '../styles/dashboard.css'
import { STORAGE_KEYS } from '../storage/keys'

const SCREEN_HINTS: ScreenHints = {
  screen: 'dashboard',
  steps: [
    { id: 'accounts', target: 'dash-accounts', titleKey: 'dashboard:hints.accounts.title', bodyKey: 'dashboard:hints.accounts.body' },
    { id: 'kpis', target: 'dash-kpis', titleKey: 'dashboard:hints.kpis.title', bodyKey: 'dashboard:hints.kpis.body' },
    { id: 'period', target: 'dash-period', titleKey: 'dashboard:hints.period.title', bodyKey: 'dashboard:hints.period.body' },
    { id: 'trend', target: 'dash-trend', titleKey: 'dashboard:hints.trend.title', bodyKey: 'dashboard:hints.trend.body' },
    { id: 'categories', target: 'dash-categories', titleKey: 'dashboard:hints.categories.title', bodyKey: 'dashboard:hints.categories.body' },
    { id: 'recent', target: 'dash-recent', titleKey: 'dashboard:hints.recent.title', bodyKey: 'dashboard:hints.recent.body' },
  ],
}

const EMPTY_DATA: DashboardData = {
  balance: 0, income: 0, expenses: 0, incomeYtd: 0, expensesYtd: 0, recurringForecast: 0,
  categorySpending: [], trend: [], recentTransactions: [], budgetProgress: [],
}

const DEFAULT_MONTHS = 6

export default function Dashboard() {
  const { t } = useTranslation('dashboard')
  const { user } = useAuth()
  const inform = useInform()
  const { isMockActive: mock } = useDevMode()
  useScreenHints(SCREEN_HINTS)

  const url = useDashboardUrl()
  const selection = useAccountSelection()
  const { base, error: baseError, loading: baseLoading, reload: reloadBase } = useDashboardBase(mock)
  const accounts = useMemo(() => base?.accounts ?? [], [base])

  // Selected account (shared with Transactions and Budget: the address wins, then the last choice, then the first account), period
  // and variants (the address wins, then what is stored on the server, then the defaults)
  const selectedId = selection.selectedId
  const selectedAccount = selectedId !== null ? accounts.find((s) => s.account.id === selectedId) : undefined
  // With a single account there is nothing to tell apart, so titles and labels stay general
  const namedAccount = selection.canChoose ? selectedAccount : undefined
  const months = url.months ?? base?.settings.months ?? DEFAULT_MONTHS
  const [variantOverride, setVariantOverride] = useState<{ trend?: ChartVariant; cat?: ChartVariant }>({})
  const trendVariant = variantOverride.trend ?? base?.settings.trendVariant ?? 'bar'
  const catVariant = variantOverride.cat ?? base?.settings.catVariant ?? 'donut'

  const query: DashboardQuery | null = !mock && base && selection.ready ? { accountId: selectedId, months, range: url.range } : null
  const { data, error: dataError, loading: dataLoading, refreshing, reload: reloadData } = useDashboardData(query)

  const [includedOverride, setIncludedOverride] = useState<number[] | null>(null)
  const included = useMemo(() => includedOverride ?? loadIncluded(accounts), [includedOverride, accounts])
  const [now] = useState(() => new Date())
  const [animate] = useState(() => localStorage.getItem(STORAGE_KEYS.animDashboard) !== 'false')

  const reportSaveError = useCallback(
    (error: unknown) => { void inform({ title: t('saveFailed'), error, tone: 'error' }) },
    [inform, t],
  )

  const connectionsInScope = useMemo(() => {
    const banks = base?.banks ?? []
    if (selectedId === null) return banks
    return banks.filter((b) => b.accounts.some((a) => a.accountId === selectedId))
  }, [base, selectedId])
  const { syncing, start: startSync } = useQuickSync(reloadBase)

  const changePeriod = (m: number) => {
    url.patch({ months: String(m), from: null, to: null })
    setAnalyticsPeriod(m).catch(reportSaveError)
  }
  const changeTrendVariant = (v: ChartVariant) => {
    setVariantOverride((o) => ({ ...o, trend: v }))
    setChartVariants({ trendVariant: v, catVariant }).catch(reportSaveError)
  }
  const changeCatVariant = (v: ChartVariant) => {
    setVariantOverride((o) => ({ ...o, cat: v }))
    setChartVariants({ trendVariant, catVariant: v }).catch(reportSaveError)
  }
  const toggleIncluded = (id: number) => {
    const next = included.includes(id) ? included.filter((e) => e !== id) : [...included, id]
    setIncludedOverride(next)
    saveIncluded(next)
  }

  const closeDialog = () => url.patch({ dialog: null, cat: null })
  const hasAccounts = mock || accounts.length > 0

  // ── Waiting and failing states ─────────────────────────────────────────
  const header = (
    <div className="cl-page-header">
      <div>
        <h1 className="cl-page-title">{t('title')}</h1>
        <div className="cl-page-sub">
          {fullDate(now)} · {user?.displayName?.split(' ')[0]
            ? t(`greeting.${dayPart(now.getHours())}`, { name: user.displayName.split(' ')[0] })
            : t(`greetingNoName.${dayPart(now.getHours())}`)}
        </div>
      </div>
    </div>
  )

  if (baseLoading || (query !== null && dataLoading && !data)) {
    return (
      <div className="cl-page cl-dashboard">
        {header}
        <div className="cl-dash-loading" role="status">
          <span className="cl-spinner" aria-hidden />
          <span className="cl-sr-only">{t('loading')}</span>
        </div>
      </div>
    )
  }

  const errorNotice = (baseError !== null || dataError !== null) && (
    <ErrorNotice
      className="cl-dash-error"
      error={baseError ?? dataError}
      title={t('loadFailed')}
      onRetry={() => { if (baseError !== null) reloadBase(); if (dataError !== null) reloadData() }}
    />
  )

  if (!hasAccounts) {
    return (
      <div className="cl-page cl-dashboard">
        {header}
        {errorNotice}
        {baseError === null && <EmptyState />}
      </div>
    )
  }

  // ── Figures ──────────────────────────────────────────────────────────────
  const figures = mock ? MOCK_DASHBOARD_DATA : data ?? EMPTY_DATA
  const debts = mock ? MOCK_DEBTS : base?.debts ?? []
  const bal = computeBalances({
    accounts, included, selectedId, recurringForecast: figures.recurringForecast, mockBalance: mock ? figures.balance : null,
  })
  const net = figures.income - figures.expenses
  const savingsRate = figures.income > 0 ? percent(net / figures.income) : '—'
  const debtTotal = debts.reduce((s, d) => s + d.remainingAmount, 0)
  const debtOriginal = debts.reduce((s, d) => s + d.originalAmount, 0)
  const repaid = debtOriginal > 0 ? Math.min(1 - debtTotal / debtOriginal, 1) : 0
  const month = monthYear(now)

  // Under the big number: running balances like the bank app (booked, incl. pending, incl. upcoming direct debits, incl. recurring);
  // without any of them the bank date, the account type or the number of included accounts.
  const balanceRest = selectedAccount
    ? selectedAccount.bankBalanceAt
      ? t('kpi.bankAt', { date: new Intl.DateTimeFormat(undefined, { dateStyle: 'short', timeStyle: 'short' }).format(new Date(selectedAccount.bankBalanceAt)) })
      : selectedAccount.account.type
    : t('kpi.accountCount', { included: included.length, total: accounts.length })
  const balanceSub = <BalanceSub lines={balanceLines(bal)} reserve={reservedBalanceLines(bal)} rest={balanceRest} />

  const analyticsTitle = url.range
    ? `${longDate(url.range.from)} – ${longDate(url.range.to)}`
    : months === 1 ? t('analytics.currentMonth') : t('analytics.lastMonths', { n: months })

  // Breakdown dialogs
  const parent = url.dialog === 'subcategories' && url.cat !== null ? figures.categorySpending.find((c) => c.id === url.cat) : undefined
  const asRows = (list: { id: number; name: string; color: string; amount: number }[]): LegendRow[] =>
    list.map((c) => ({ key: String(c.id), id: c.id, name: c.name, color: c.color, amount: c.amount }))
  const listType = url.dialog === 'income' ? 'Income' : url.dialog === 'expense' ? 'Expense' : null
  const openCategory = (id: number) => url.patch({ dialog: 'subcategories', cat: String(id) })
  const openList = (type: 'Income' | 'Expense') => url.patch({ dialog: type === 'Income' ? 'income' : 'expense' })

  const kpi = (label: string, value: string, icon: string, tone: StatTone, sub?: ReactNode) => (
    <StatCard label={label} value={value} icon={icon} tone={tone} subText={sub} />
  )

  return (
    <div className={`cl-page cl-dashboard${animate ? ' cl-dashboard--animated' : ''}`} aria-busy={refreshing || undefined}>
      {header}
      {errorNotice}

      {!mock && (
        <AccountBar
          selection={selection}
          onOpenBalanceSettings={() => url.patch({ dialog: 'balance' })}
          syncCount={connectionsInScope.length}
          syncing={syncing}
          onSync={() => void startSync(connectionsInScope.map((b) => b.id))}
        />
      )}

      <div className={`cl-dashboard-grid${refreshing ? ' cl-dash-refreshing' : ''}`}>
        <div className="cl-dashboard-kpis" data-hint="dash-kpis">
          {kpi(t('kpi.balance'), money(bal.current), 'account_balance_wallet', bal.current >= 0 ? 'action' : 'expense', balanceSub)}
          {kpi(namedAccount ? t('kpi.netFor', { name: namedAccount.account.name }) : t('kpi.net'), money(net), 'balance', net >= 0 ? 'income' : 'expense', month)}
          {kpi(t('kpi.income'), money(figures.income), 'arrow_downward', 'income', t('kpi.ytd', { month, amount: money(figures.incomeYtd) }))}
          {kpi(t('kpi.expenses'), money(figures.expenses), 'arrow_upward', 'expense', t('kpi.ytd', { month, amount: money(figures.expensesYtd) }))}
          {kpi(t('kpi.savings'), savingsRate, 'savings', 'action', t('kpi.savingsSub'))}
          {kpi(t('kpi.debts'), money(debtTotal), 'credit_card', 'expense', t('kpi.repaid', { pct: percent(repaid) }))}
        </div>

        <div className="cl-dashboard-main">
          <section className="cl-card cl-card-pad cl-dash-analytics" aria-labelledby="dash-analytics-title">
            <div className="cl-dash-analytics-head">
              <h2 id="dash-analytics-title" className="cl-card-title">
                <span className="material-icons" aria-hidden>insights</span>
                {t('analytics.title')} {'–'} {analyticsTitle}
              </h2>
              <div data-hint="dash-period">
                <Segmented
                  size="sm"
                  ariaLabel={t('period.label')}
                  value={url.range ? 'custom' : String(months)}
                  onChange={(v) => (v === 'custom' ? url.patch({ dialog: 'range' }) : changePeriod(Number(v)))}
                  options={[
                    ...PERIOD_MONTHS.map((m) => ({ value: String(m), label: t('period.months', { n: m }) })),
                    { value: 'custom', label: <span className="cl-dash-custom-label">{t('period.custom')}</span>, icon: <CalendarBlank size={14} aria-hidden /> },
                  ]}
                />
              </div>
            </div>

            <div className="cl-dash-section" data-hint="dash-trend">
              <div className="cl-dash-section-head">
                <h3 className="cl-card-subtitle">
                  <span className="material-icons" aria-hidden>bar_chart</span>
                  {t('trend.title')}
                </h3>
                <Segmented
                  size="sm"
                  ariaLabel={t('trend.variants')}
                  value={trendVariant}
                  onChange={changeTrendVariant}
                  options={[
                    { value: 'bar', label: t('variant.bar') },
                    { value: 'area', label: t('variant.line') },
                    { value: 'donut', label: t('variant.share') },
                  ]}
                />
              </div>
              <TrendChart variant={trendVariant} points={figures.trend} animate={animate} onOpenList={mock ? undefined : openList} />
            </div>

            <div className="cl-analytics-divider" />

            <div className="cl-dash-section" data-hint="dash-categories">
              <div className="cl-dash-section-head">
                <h3 className="cl-card-subtitle">
                  <span className="material-icons" aria-hidden>donut_large</span>
                  {t('cat.title')}
                </h3>
                <Segmented
                  size="sm"
                  ariaLabel={t('cat.variants')}
                  value={catVariant}
                  onChange={changeCatVariant}
                  options={[
                    { value: 'bar', label: t('variant.bar') },
                    { value: 'area', label: t('variant.rose') },
                    { value: 'donut', label: t('variant.donut') },
                  ]}
                />
              </div>
              <CategoryChart
                variant={catVariant}
                categories={figures.categorySpending}
                animate={animate}
                onOpenCategory={openCategory}
                onShowAll={() => url.patch({ dialog: 'categories' })}
              />
            </div>
          </section>

          <RecentCard transactions={figures.recentTransactions} accountName={namedAccount?.account.name} />
        </div>
      </div>

      <BalanceDialog
        open={url.dialog === 'balance'}
        onClose={closeDialog}
        accounts={accounts}
        included={included}
        onToggle={toggleIncluded}
        total={bal.includedTotal}
      />
      <RangeDialog
        open={url.dialog === 'range'}
        onClose={closeDialog}
        range={url.range}
        onApply={(from, to) => url.patch({ from, to, dialog: null })}
        onReset={() => url.patch({ from: null, to: null, dialog: null })}
      />
      <CategoryListDialog
        open={url.dialog === 'categories'}
        onClose={closeDialog}
        title={t('cat.allTitle')}
        rows={asRows(figures.categorySpending)}
      />
      <CategoryListDialog
        open={url.dialog === 'subcategories' && parent !== undefined}
        onClose={closeDialog}
        title={t('cat.subTitle', { name: parent?.name ?? '' })}
        rows={asRows(parent?.children ?? [])}
      />
      {listType && (
        <TxListDialog
          open
          onClose={closeDialog}
          query={{ type: listType, accountId: selectedId, months, range: url.range }}
        />
      )}
    </div>
  )
}
