import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { RefreshCw, X } from 'lucide-react'
import * as txApi from '../api/transactions'
import * as recurApi from '../api/recurringTransactions'
import * as debtsApi from '../api/debts'
import Modal from '../components/shared/Modal'
import ErrorNotice from '../components/feedback/ErrorNotice'
import LoadingButton from '../components/controls/LoadingButton'
import Tip from '../components/Layout/Tip'
import AccountSelector from '../components/shared/AccountSelector'
import { useAccountSelection } from '../hooks/useAccountSelection'
import { useConfirm, useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import DebtForm from './debts/DebtForm'
import BulkBar from './transactions/BulkBar'
import FilterBar, { type TypeFilter } from './transactions/FilterBar'
import RecurringConfirmForm from './transactions/RecurringConfirmForm'
import RecurringPanel from './transactions/RecurringPanel'
import TransactionsTable from './transactions/TransactionsTable'
import { useBankSync } from './transactions/useBankSync'
import { usePageData, useSelection, useUrlParams } from './transactions/hooks'
import { TX_ACT } from './transactions/classes'
import { csv, monthParam, parseMonthParam, type Cat, type RT, type Suggestion, type Tx } from './transactions/shared'

const SCREEN_HINTS: ScreenHints = {
  screen: 'transactions',
  steps: [
    { id: 'account', target: 'tx-account', titleKey: 'transactions:hints.account.title', bodyKey: 'transactions:hints.account.body' },
    { id: 'sync', target: 'sync', titleKey: 'transactions:hints.sync.title', bodyKey: 'transactions:hints.sync.body' },
    { id: 'calendar', target: 'calendar', titleKey: 'transactions:hints.calendar.title', bodyKey: 'transactions:hints.calendar.body' },
    { id: 'filters', target: 'filters', titleKey: 'transactions:hints.filters.title', bodyKey: 'transactions:hints.filters.body' },
    { id: 'list', target: 'list', titleKey: 'transactions:hints.list.title', bodyKey: 'transactions:hints.list.body' },
    { id: 'rowActions', target: 'rowActions', titleKey: 'transactions:hints.rowActions.title', bodyKey: 'transactions:hints.rowActions.body' },
  ],
}

interface Notice { id: number; title: string; error: unknown }

const numParam = (value: string | null): number | null => {
  const n = value ? Number(value) : NaN
  return Number.isInteger(n) ? n : null
}

/**
 * Transactions page. The view (calendar/list, month), the filters, the opened row, the inline category edit and the open dialog
 * live in the URL, so F5 keeps them; the bulk selection lives in sessionStorage because it can hold thousands of ids.
 */
export default function Transactions() {
  const { t } = useTranslation('transactions')
  const confirm = useConfirm()
  const inform = useInform()
  useScreenHints(SCREEN_HINTS)

  const { params, update } = useUrlParams()
  const { data, loading, loadError, reload, patch } = usePageData()
  const { transactions, recurring: allRecurring, categories, bankConnections, suggestions: allSuggestions, lenders } = data

  // The account choice is shared with Dashboard and Budget (?account=<id> or ?account=all); rows without an account only show under "all"
  const accountSelection = useAccountSelection()
  const { selectedId } = accountSelection
  const inScope = (accountId: number | null) => selectedId === null || accountId === selectedId
  const recurring = allRecurring.filter((rt) => inScope(rt.accountId))
  const suggestions = allSuggestions.filter((s) => inScope(s.accountId))

  const [selectedRaw, setSelected] = useSelection()
  const [search, setSearchState] = useState(() => params.get('q') ?? '')
  const [notices, setNotices] = useState<Notice[]>([])
  const [bulkWorking, setBulkWorking] = useState(false)
  const [recurringBusyId, setRecurringBusyId] = useState<number | null>(null)
  const [suggestionWorking, setSuggestionWorking] = useState<string | null>(null)
  const [rtBusyId, setRtBusyId] = useState<number | null>(null)

  const addNotice = (title: string, error: unknown) =>
    setNotices((prev) => [...prev, { id: Date.now() + prev.length, title, error }])
  const dismissNotice = (id: number) => setNotices((prev) => prev.filter((n) => n.id !== id))

  // ── State from the URL ────────────────────────────────────────────────────
  const view = params.get('view') === 'list' ? 'list' : 'calendar'
  const { year, month } = parseMonthParam(params.get('month'))
  const typeParam = params.get('type')
  const typeFilter: TypeFilter = typeParam === 'Income' || typeParam === 'Expense' ? typeParam : ''
  const filterMonths = csv(params.get('months'))
  const filterCats = csv(params.get('cat'))
  const expandedId = numParam(params.get('detail'))
  const inlineCatId = numParam(params.get('catedit'))
  const dialog = params.get('dialog')
  const dialogTxId = numParam(params.get('for'))
  const dialogPattern = params.get('pattern')

  const recurringTx = dialog === 'recurring' ? transactions.find((x) => x.id === dialogTxId) ?? null : null
  const debtTx = dialog === 'debt' ? transactions.find((x) => x.id === dialogTxId) ?? null : null
  const suggestionTx = dialog === 'suggestion' ? allSuggestions.find((s) => s.pattern === dialogPattern) ?? null : null
  const closeDialog = () => update({ dialog: null, for: null, pattern: null })

  // ── Filtering and selection ───────────────────────────────────────────────
  const needle = search.toLowerCase()
  const filtered = transactions.filter((tx) => {
    const matchSearch = !needle || tx.description.toLowerCase().includes(needle) || (tx.category?.name ?? '').toLowerCase().includes(needle)
    const matchType = !typeFilter || tx.type === typeFilter
    const matchMonth = filterMonths.length === 0 || filterMonths.includes(String(new Date(tx.date).getMonth()))
    const matchAcc = inScope(tx.accountId)
    const matchCat = filterCats.length === 0 || filterCats.includes(String(tx.categoryId))
    return matchSearch && matchType && matchMonth && matchAcc && matchCat
  })
  const canReset = search !== '' || typeFilter !== '' || filterMonths.length > 0 || filterCats.length > 0

  const existingIds = new Set(transactions.map((tx) => tx.id))
  const selected = new Set([...selectedRaw].filter((id) => existingIds.has(id)))
  const selectedTx = transactions.filter((tx) => selected.has(tx.id))
  const deletableCount = selectedTx.filter((tx) => !tx.isBankSynced).length
  const allShownSelected = filtered.length > 0 && filtered.every((tx) => selected.has(tx.id))

  const setSearch = (value: string) => {
    setSearchState(value)
    update({ q: value })
  }
  const toggleFilter = (kind: 'month' | 'cat', value: string) => {
    const key = kind === 'month' ? 'months' : kind
    const current = csv(params.get(key))
    const next = current.includes(value) ? current.filter((v) => v !== value) : [...current, value]
    update({ [key]: next.join(',') })
  }
  const resetFilters = () => {
    setSearchState('')
    update({ q: null, type: null, months: null, cat: null })
  }
  const stepMonth = (delta: -1 | 1) => {
    const d = new Date(year, month + delta, 1)
    const now = new Date()
    const isCurrent = d.getFullYear() === now.getFullYear() && d.getMonth() === now.getMonth()
    update({ month: isCurrent ? null : monthParam(d.getFullYear(), d.getMonth()) })
  }

  const toggleSelect = (id: number) =>
    setSelected((prev) => {
      const next = new Set(prev)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  const toggleSelectAll = () => setSelected(allShownSelected ? new Set() : new Set(filtered.map((tx) => tx.id)))

  // ── Sync ──────────────────────────────────────────────────────────────────
  const { running: syncing, syncAll } = useBankSync(reload)
  const handleSync = async () => {
    const failures = await syncAll(bankConnections)
    failures.forEach((f) => addNotice(t('sync.failedTitle', { bank: f.bank }), f.error))
  }

  // ── Actions ───────────────────────────────────────────────────────────────
  const handleInlineCategory = async (tx: Tx, categoryId: number | null) => {
    try {
      await txApi.update(tx.id, {
        amount: tx.amount, description: tx.description, date: tx.date, categoryId,
        accountId: tx.accountId, debtId: tx.debtId, type: tx.type, notes: tx.notes,
      })
    } catch (e) {
      addNotice(t('table.categoryFailed', { name: tx.description }), e)
    } finally {
      update({ catedit: null })
      await reload()
    }
  }

  const recurringRequest = (tx: Tx, name: string, endDate: string | null, dayOfMonth: number): recurApi.CreateRequest => ({
    description: name,
    amount: tx.amount,
    type: tx.type === 'Income' ? 'Income' : 'Expense',
    categoryId: tx.categoryId,
    accountId: tx.accountId,
    dayOfMonth,
    endDate,
    sourceTransactionId: tx.id,
  })

  // The two save functions reject on failure: the form stays open and shows the full error.
  const saveRecurring = async (name: string, endDate: string | null) => {
    const tx = recurringTx
    if (!tx) return
    setRecurringBusyId(tx.id)
    try {
      await recurApi.create(recurringRequest(tx, name, endDate, new Date(tx.date).getDate()))
      void reload()
    } finally {
      setRecurringBusyId(null)
    }
  }

  const saveSuggestion = async (name: string, endDate: string | null) => {
    const s = suggestionTx
    if (!s) return
    setSuggestionWorking(s.pattern)
    try {
      await recurApi.create({
        description: name, amount: s.amount, type: s.type, categoryId: s.categoryId, accountId: s.accountId,
        dayOfMonth: s.suggestedDayOfMonth, endDate,
      })
      void reload()
    } finally {
      setSuggestionWorking(null)
    }
  }

  const dismissSuggestion = async (s: Suggestion, name: string) => {
    setSuggestionWorking(s.pattern)
    try {
      await recurApi.dismissSuggestion(s.pattern, s.amount)
      patch((prev) => ({ ...prev, suggestions: prev.suggestions.filter((x) => x.pattern !== s.pattern) }))
    } catch (e) {
      addNotice(t('table.dismissFailed', { name }), e)
    } finally {
      setSuggestionWorking(null)
    }
  }

  const handleSaveDebt = async (input: debtsApi.DebtInput) => {
    await debtsApi.create(input)
    // The source transaction is stored as recurring together with the loan, no separate confirmation step.
    const tx = debtTx
    if (tx) {
      try {
        await recurApi.create(recurringRequest(tx, input.name, null, new Date(tx.date).getDate()))
      } catch (e) {
        await inform({
          title: t('debt.recurringFailedTitle'),
          message: t('debt.recurringFailedMessage', { name: input.name }),
          error: e,
          tone: 'error',
        })
      }
    }
    await reload()
  }

  const toggleRtActive = async (rt: RT) => {
    setRtBusyId(rt.id)
    try {
      await recurApi.toggle(rt.id)
      await reload()
    } catch (e) {
      addNotice(t('recurring.toggleFailed', { name: rt.description }), e)
    } finally {
      setRtBusyId(null)
    }
  }

  const deleteRt = async (rt: RT) => {
    const ok = await confirm({
      title: t('recurring.confirmRemove.title'),
      message: t('recurring.confirmRemove.message', { name: rt.description }),
      confirmLabel: t('recurring.confirmRemove.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    setRtBusyId(rt.id)
    try {
      await recurApi.remove(rt.id)
      await reload()
    } catch (e) {
      addNotice(t('recurring.removeFailed', { name: rt.description }), e)
    } finally {
      setRtBusyId(null)
    }
  }

  const bulkDelete = async () => {
    const locked = selectedTx.length - deletableCount
    const ok = await confirm({
      title: t('bulk.confirmTitle'),
      message: (
        <>
          <p>{t('bulk.confirmDelete', { count: deletableCount })}</p>
          {locked > 0 && <p>{t('bulk.confirmLocked', { count: locked })}</p>}
        </>
      ),
      confirmLabel: t('bulk.confirmButton'),
      tone: 'danger',
    })
    if (!ok) return
    setBulkWorking(true)
    try {
      const { deleted } = await txApi.bulkDelete([...selected])
      const skipped = selected.size - deleted
      setSelected(new Set())
      await reload()
      if (skipped > 0) {
        await inform({
          title: t('bulk.resultTitle'),
          message: `${t('bulk.deleted', { count: deleted })} ${t('bulk.skipped', { count: skipped })}`,
          tone: 'info',
        })
      }
    } catch (e) {
      addNotice(t('bulk.deleteFailed'), e)
    } finally {
      setBulkWorking(false)
    }
  }

  const bulkCategory = async (categoryId: number | null) => {
    setBulkWorking(true)
    try {
      await txApi.bulkUpdateCategory([...selected], categoryId)
      setSelected(new Set())
      await reload()
    } catch (e) {
      addNotice(t('bulk.categoryFailed'), e)
    } finally {
      setBulkWorking(false)
    }
  }

  const addCategory = (cat: Cat) =>
    patch((prev) => ({ ...prev, categories: [...prev.categories, cat] }))

  return (
    <div className="cl-page">
      {(notices.length > 0 || loadError != null) && (
        <div className="cl-tx-notices cl-scroll top-[calc(var(--topbar-h)+0.75rem)] right-4 z-900 flex max-h-[calc(var(--app-h)-var(--topbar-h)-1.5rem)] w-[min(42rem,calc(var(--app-w)-2rem))] flex-col gap-2 overflow-y-auto [position:fixed] to-760:right-2 to-760:w-[calc(var(--app-w)-1rem)]">
          {loadError != null && <ErrorNotice error={loadError} title={t('load.failedTitle')} onRetry={() => void reload()} />}
          {notices.map((n) => (
            <div key={n.id} className="cl-tx-notice flex items-start gap-1 rounded-card [background:var(--c-surface)] [box-shadow:var(--s-lg)]">
              <ErrorNotice error={n.error} title={n.title} />
              <Tip label={t('dismissNotice')} side="bottom">
                <button type="button" className={TX_ACT} aria-label={t('dismissNotice')} onClick={() => dismissNotice(n.id)}><X size={16} aria-hidden /></button>
              </Tip>
            </div>
          ))}
        </div>
      )}

      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">{t('subtitle')}</div>
        </div>
        {bankConnections.length > 0 && (
          <Tip label={t('sync.tooltip')} side="bottom">
            <LoadingButton className="cl-btn cl-btn-primary" loading={syncing} onClick={() => void handleSync()} data-hint="sync">
              <RefreshCw size={14} aria-hidden />
              {t('sync.button')}
            </LoadingButton>
          </Tip>
        )}
      </div>

      <AccountSelector selection={accountSelection} hint="tx-account" />

      <RecurringPanel
        recurring={recurring}
        loading={loading}
        view={view}
        onViewChange={(v) => update({ view: v === 'calendar' ? null : v })}
        year={year}
        month={month}
        onMonthStep={stepMonth}
        onDelete={(rt) => void deleteRt(rt)}
        onToggleActive={(rt) => void toggleRtActive(rt)}
        busyId={rtBusyId}
      />

      <FilterBar
        search={search}
        onSearch={setSearch}
        type={typeFilter}
        onType={(v) => update({ type: v })}
        months={filterMonths}
        cats={filterCats}
        onToggle={toggleFilter}
        categories={categories}
        canReset={canReset}
        onReset={resetFilters}
      />

      <BulkBar
        shownCount={filtered.length}
        selectedCount={selected.size}
        allSelected={allShownSelected}
        onToggleAll={toggleSelectAll}
        categories={categories}
        onCategory={(id) => void bulkCategory(id)}
        onCategoryCreated={addCategory}
        canDelete={deletableCount > 0}
        working={bulkWorking}
        onDelete={() => void bulkDelete()}
        onClear={() => setSelected(new Set())}
      />

      <TransactionsTable
        rows={filtered}
        loading={loading}
        categories={categories}
        suggestions={suggestions}
        selected={selected}
        onToggleSelect={toggleSelect}
        expandedId={expandedId}
        onToggleExpand={(id) => update({ detail: expandedId === id ? null : String(id) })}
        inlineCatId={inlineCatId}
        onInlineCat={(id) => update({ catedit: id == null ? null : String(id) })}
        onCategoryChange={(tx, id) => void handleInlineCategory(tx, id)}
        onCategoryCreated={addCategory}
        onMarkRecurring={(tx) => update({ dialog: 'recurring', for: String(tx.id), pattern: null })}
        onOpenSuggestion={(s) => update({ dialog: 'suggestion', pattern: s.pattern, for: null })}
        onDismissSuggestion={(s) => void dismissSuggestion(s, s.description)}
        onAddAsDebt={(tx) => update({ dialog: 'debt', for: String(tx.id), pattern: null })}
        suggestionWorking={suggestionWorking}
        recurringBusyId={recurringBusyId}
      />

      {recurringTx && (
        <Modal title={t('form.title')} onClose={closeDialog}>
          <RecurringConfirmForm tx={recurringTx} onSave={saveRecurring} onClose={closeDialog} />
        </Modal>
      )}

      {suggestionTx && (
        <Modal title={t('form.title')} onClose={closeDialog}>
          <RecurringConfirmForm tx={{ description: suggestionTx.description, date: suggestionTx.lastDate }} onSave={saveSuggestion} onClose={closeDialog} />
        </Modal>
      )}

      {debtTx && (
        <Modal title={t('debt.title')} onClose={closeDialog}>
          <DebtForm
            lenders={lenders}
            accounts={accountSelection.accounts}
            initial={{
              name: debtTx.description,
              monthlyPayment: debtTx.amount,
              startDate: debtTx.date.slice(0, 10),
              originalAmount: debtTx.amount,
              remainingAmount: debtTx.amount,
              accountId: debtTx.accountId,
            }}
            onSave={handleSaveDebt}
            onClose={closeDialog}
          />
        </Modal>
      )}
    </div>
  )
}
