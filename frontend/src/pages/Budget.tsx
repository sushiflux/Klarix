import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { PencilSimple, Plus, Wallet } from '@phosphor-icons/react'
import * as budgetApi from '../api/budgets'
import * as catApi from '../api/categories'
import { formatDate } from '../i18n/format'
import { useConfirm, useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import CornerAction from '../components/controls/CornerAction'
import AccountSelector from '../components/shared/AccountSelector'
import { useAccountSelection } from '../hooks/useAccountSelection'
import ErrorNotice from '../components/feedback/ErrorNotice'
import Modal from '../components/shared/Modal'
import CategoryIcon from '../components/shared/CategoryIcon'
import BudgetForm from './budget/BudgetForm'
import { money } from './budget/amount'
import { BD_TILE } from './budget/classes'
import { useUrlParams } from '../hooks/useUrlParams'
import { useBudgetAlerts } from '../context/budgetAlertsState'
import { isOverBudget } from './budget/overCount'

type BudgetItem = budgetApi.BudgetItem

// From this share of the plan on, a budget counts as "almost full".
const WARN_PERCENT = 80

// The open dialog lives in the URL (?dialog=new | ?dialog=edit&id=<budget id>), so F5 keeps it.
const URL_DEFAULTS = { dialog: '', id: '' }

const SCREEN_HINTS: ScreenHints = {
  screen: 'budget',
  steps: [
    { id: 'account', target: 'budget-account', titleKey: 'budget:hints.account.title', bodyKey: 'budget:hints.account.body' },
    { id: 'kpis', target: 'budget-kpis', titleKey: 'budget:hints.kpis.title', bodyKey: 'budget:hints.kpis.body' },
    { id: 'add', target: 'budget-add', titleKey: 'budget:hints.add.title', bodyKey: 'budget:hints.add.body' },
    { id: 'cards', target: 'budget-cards', titleKey: 'budget:hints.cards.title', bodyKey: 'budget:hints.cards.body' },
    { id: 'progress', target: 'budget-progress', titleKey: 'budget:hints.progress.title', bodyKey: 'budget:hints.progress.body' },
  ],
}

type Status = 'over' | 'warn' | 'ok'
const statusOf = (actual: number, planned: number): Status =>
  isOverBudget(actual, planned) ? 'over' : planned > 0 && (actual / planned) * 100 > WARN_PERCENT ? 'warn' : 'ok'

// Key figures and budget cards. The status colours (ok, warn, over) are chosen per card; the accent lines (::before) of the
// key figure and the card's corner tab stay CSS (pages/budget/budget-page.css, components/controls/corner-action.css).
const KPI = 'cl-bd-kpi relative overflow-hidden rounded-md p-[1rem_1.25rem] [background:var(--c-surface)] [border:1px_solid_var(--c-border)] [box-shadow:var(--s-sm)] leicht:rounded-card leicht:[border-color:transparent] leicht:[box-shadow:none]'
const KPI_LABEL = 'cl-bd-kpi-label text-[0.72rem] text-text-2 uppercase [font-weight:600] [letter-spacing:0.07em]'
const KPI_VALUE = 'cl-bd-kpi-value mt-[0.4rem] text-[1.6rem] wrap-anywhere [font-weight:600] [line-height:1.15] text-text'
const KPI_VALUE_OVER = 'cl-bd-kpi-value mt-[0.4rem] text-[1.6rem] wrap-anywhere [font-weight:600] [line-height:1.15] text-expense'
const KPI_SUB = 'cl-bd-kpi-sub mt-1 text-[0.8rem] text-text-2'
// The card's frame and fill come from .cl-tabbed; "Leicht" makes it borderless with the card radius
const CARD = 'cl-bd-card cl-tabbed flex min-w-0 flex-col p-5 leicht:rounded-card leicht:[border-color:transparent] leicht:[box-shadow:none]'
const SPENT_VALUE = 'cl-bd-spent-value text-[1.6rem] wrap-anywhere [font-weight:600] [line-height:1.1] text-text'
const SPENT_VALUE_OVER = 'cl-bd-spent-value text-[1.6rem] wrap-anywhere [font-weight:600] [line-height:1.1] text-expense'
const FILL_OK = 'cl-bd-bar-fill h-full rounded-badge [background:var(--c-income)]'
const FILL_WARN = 'cl-bd-bar-fill h-full rounded-badge [background:var(--c-warning)]'
const FILL_OVER = 'cl-bd-bar-fill h-full rounded-badge [background:var(--c-expense)]'
const DIFF_OK = 'cl-bd-line-diff text-income [font-weight:600]'
const DIFF_WARN = 'cl-bd-line-diff text-warning [font-weight:600]'
const DIFF_OVER = 'cl-bd-line-diff text-expense [font-weight:600]'
const META = 'cl-bd-meta flex flex-col gap-[0.1rem]'
const META_LABEL = 'cl-bd-meta-label text-[0.68rem] text-text-2 uppercase [font-weight:600] [letter-spacing:0.06em]'
const STATUS_OK = 'cl-bd-meta-value cl-bd-status text-[0.85rem] [font-weight:600] text-income'
const STATUS_WARN = 'cl-bd-meta-value cl-bd-status text-[0.85rem] [font-weight:600] text-warning'
const STATUS_OVER = 'cl-bd-meta-value cl-bd-status text-[0.85rem] [font-weight:600] text-expense'

export default function Budget() {
  const { t } = useTranslation('budget')
  const confirm = useConfirm()
  const inform = useInform()
  useScreenHints(SCREEN_HINTS)
  // The sidebar badge counts the budgets over their plan: it is told when a budget was saved or deleted here
  const { invalidate: invalidateBadge } = useBudgetAlerts()

  // The month shown is the current one, fixed when the page opens
  const [{ month, year }] = useState(() => {
    const now = new Date()
    return { month: now.getMonth() + 1, year: now.getFullYear() }
  })
  const monthLabel = formatDate(new Date(year, month - 1, 1), { month: 'long', year: 'numeric' })

  const [budgets, setBudgets] = useState<BudgetItem[]>([])
  const [cats, setCats] = useState<catApi.Category[]>([])
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [reloadKey, setReloadKey] = useState(0)
  const [url, setUrl] = useUrlParams(URL_DEFAULTS)

  // The account choice is shared with Dashboard and Transactions (?account=<id> or ?account=all). It limits the spending ("actual") to
  // the bookings of that account; the planned amounts belong to the category, not to an account.
  const accountSelection = useAccountSelection()
  const { ready, selectedId, selected, canChoose } = accountSelection

  useEffect(() => {
    if (!ready) return
    let alive = true
    Promise.all([budgetApi.getByMonth(month, year, selectedId), catApi.getAll()])
      .then(([b, c]) => {
        if (!alive) return
        setBudgets(b)
        setCats(c)
        setLoadError(null)
      })
      .catch((err) => { if (alive) setLoadError(err) })
      .finally(() => { if (alive) setLoading(false) })
    return () => { alive = false }
  }, [month, year, reloadKey, ready, selectedId])

  const retry = () => { setLoading(true); setReloadKey((k) => k + 1) }
  const refresh = async () => {
    const [b, c] = await Promise.all([budgetApi.getByMonth(month, year, selectedId), catApi.getAll()])
    setBudgets(b)
    setCats(c)
  }

  const totalPlanned = budgets.reduce((s, b) => s + b.plannedAmount, 0)
  const totalActual = budgets.reduce((s, b) => s + b.actual, 0)
  const remaining = totalPlanned - totalActual
  const isOver = totalActual > totalPlanned

  const editId = /^\d+$/.test(url.id) ? parseInt(url.id, 10) : null
  const editedBudget = editId !== null ? budgets.find((b) => b.id === editId) : undefined
  const closeDialog = () => setUrl({ dialog: '', id: '' })

  const handleSave = async (categoryId: number, amount: number) => {
    await budgetApi.upsert({ categoryId, plannedAmount: amount, month, year })
    await refresh()
    invalidateBadge()
  }

  const handleDelete = async (b: BudgetItem) => {
    const name = b.category?.name ?? t('card.unknownCategory')
    const ok = await confirm({
      title: t('delete.title', { name }),
      message: t('delete.message', { name, amount: money(b.plannedAmount), month: monthLabel }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await budgetApi.remove(b.id)
      await refresh()
      invalidateBadge()
    } catch (err) {
      await inform({ title: t('errors.delete', { name }), error: err, tone: 'error' })
    }
  }

  const dialogOpen = !loading && (url.dialog === 'new' || (url.dialog === 'edit' && editedBudget !== undefined))

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">{t('subtitle', { month: monthLabel })}</div>
        </div>
      </div>

      <AccountSelector selection={accountSelection} hint="budget-account" />

      {loadError != null && (
        <div className="cl-bd-notice mb-5"><ErrorNotice error={loadError} title={t('errors.load')} onRetry={retry} /></div>
      )}

      {loading ? (
        <div className="cl-bd-loading flex min-h-[200px] justify-center p-[4rem_0]"><div className="cl-spinner" role="status" aria-label={t('loading')} /></div>
      ) : loadError != null ? null : budgets.length === 0 ? (
        <div className="cl-card cl-bd-empty flex flex-col items-center gap-2 p-[3.5rem_1.5rem] text-center text-text-2">
          <Wallet size={40} aria-hidden />
          <div className="cl-bd-empty-title text-[1rem] text-text [font-weight:600]">{t('empty.title', { month: monthLabel })}</div>
          <div className="cl-bd-empty-text mb-4 max-w-[52ch] text-[0.875rem]">{t('empty.text')}</div>
          <button type="button" className="cl-btn cl-add-accent" data-hint="budget-add" onClick={() => setUrl({ dialog: 'new', id: '' })}>
            <Plus size={16} aria-hidden /> {t('add')}
          </button>
        </div>
      ) : (
        <>
          <div className="cl-bd-kpis mb-5 grid grid-cols-[repeat(auto-fit,minmax(min(220px,100%),1fr))] gap-4" data-hint="budget-kpis">
            <div className={KPI}>
              <div className={KPI_LABEL}>{t('kpi.planned')}</div>
              <div className={KPI_VALUE}>{money(totalPlanned)}</div>
              <div className={KPI_SUB}>{t('kpi.plannedSub')}</div>
            </div>
            <div className={KPI}>
              <div className={KPI_LABEL}>{t('kpi.actual')}</div>
              <div className={KPI_VALUE}>{money(totalActual)}</div>
              <div className={KPI_SUB}>{canChoose && selected ? t('kpi.actualSubFor', { name: selected.account.name }) : t('kpi.actualSub')}</div>
            </div>
            <div className={KPI} data-tone={isOver ? 'over' : 'ok'}>
              <div className={KPI_LABEL}>{t('kpi.remaining')}</div>
              <div className={isOver ? KPI_VALUE_OVER : KPI_VALUE}>{money(remaining)}</div>
              <div className={KPI_SUB}>{isOver ? t('kpi.over') : t('kpi.available')}</div>
            </div>
          </div>

          <ul className="cl-bd-grid m-0 grid grid-cols-[repeat(auto-fill,minmax(min(300px,100%),1fr))] items-stretch gap-5 p-0 [list-style:none]" data-hint="budget-cards">
            <li>
              <button type="button" className="cl-bd-add cl-add-accent flex h-full min-h-[120px] w-full flex-col items-center justify-center gap-2 rounded-md text-[0.875rem] [font-family:inherit]" data-hint="budget-add" onClick={() => setUrl({ dialog: 'new', id: '' })}>
                <Plus size={28} aria-hidden />
                <span>{t('add')}</span>
              </button>
            </li>
            {budgets.map((b, i) => {
              const name = b.category?.name ?? t('card.unknownCategory')
              const percent = b.plannedAmount > 0 ? (b.actual / b.plannedAmount) * 100 : 0
              const status = statusOf(b.actual, b.plannedAmount)
              return (
                <li key={b.id} className={CARD} data-status={status}>
                  <CornerAction kind="delete" label={t('card.delete', { name })} onClick={() => handleDelete(b)} />
                  <div className="cl-bd-card-head mb-[0.875rem] flex min-w-0 items-center gap-3 pr-[calc(var(--cl-tab)_-_0.5rem)]">
                    <span className={BD_TILE} style={{ background: (b.category?.color ?? 'var(--c-primary)') + '22', color: b.category?.color ?? 'var(--c-primary-text)' }}>
                      <CategoryIcon icon={b.category?.icon ?? 'category'} size={18} />
                    </span>
                    <span className="cl-bd-card-name min-w-0 text-[0.95rem] text-text wrap-anywhere [font-weight:600]">{name}</span>
                  </div>

                  <div className="cl-bd-spent flex flex-1 flex-col gap-[0.1rem]">
                    <span className={status === 'over' ? SPENT_VALUE_OVER : SPENT_VALUE}>{money(b.actual)}</span>
                    <span className="cl-bd-spent-label text-[0.8rem] text-text-2">{t('card.spent')}</span>
                  </div>

                  <div
                    className="cl-bd-bar m-[0.75rem_0_0.4rem] h-[8px] overflow-hidden rounded-badge [background:var(--c-surface-2)]"
                    role="progressbar"
                    aria-label={t('card.progress', { name })}
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={Math.min(Math.round(percent), 100)}
                    aria-valuetext={t('card.of', { percent: Math.round(percent), planned: money(b.plannedAmount) })}
                    data-hint={i === 0 ? 'budget-progress' : undefined}
                  >
                    <div className={status === 'over' ? FILL_OVER : status === 'warn' ? FILL_WARN : FILL_OK} style={{ width: `${Math.min(percent, 100).toFixed(1)}%` }} />
                  </div>
                  <div className="cl-bd-line mb-3 flex flex-wrap justify-between gap-[0.25rem_0.75rem] text-[0.78rem]">
                    <span className="cl-bd-line-of text-text-2">{t('card.of', { percent: Math.round(percent), planned: money(b.plannedAmount) })}</span>
                    <span className={status === 'over' ? DIFF_OVER : status === 'warn' ? DIFF_WARN : DIFF_OK}>
                      {status === 'over' ? t('card.overBy', { amount: money(b.actual - b.plannedAmount) }) : t('card.free', { amount: money(b.plannedAmount - b.actual) })}
                    </span>
                  </div>

                  <div className="cl-bd-foot flex flex-wrap items-center gap-[0.5rem_1.5rem] pt-3 [border-top:1px_solid_var(--c-border-l)]">
                    <div className={META}>
                      <span className={META_LABEL}>{t('card.planned')}</span>
                      <span className="cl-bd-meta-value text-[0.85rem] text-text [font-weight:600]">{money(b.plannedAmount)}</span>
                    </div>
                    <div className={META}>
                      <span className={META_LABEL}>{t('card.status')}</span>
                      <span className={status === 'over' ? STATUS_OVER : status === 'warn' ? STATUS_WARN : STATUS_OK}>{t(`status.${status}`)}</span>
                    </div>
                    <button type="button" className="cl-bd-edit ml-auto inline-flex min-h-(--target) cursor-pointer items-center gap-[0.4rem] rounded-sm p-[0_0.75rem] text-text-2 [background:transparent] [border:none] hover:text-text hover:[background:var(--c-surface-2)]" aria-label={t('card.edit', { name })} onClick={() => setUrl({ dialog: 'edit', id: String(b.id) })}>
                      <PencilSimple size={16} aria-hidden />
                      {t('card.editShort')}
                    </button>
                  </div>
                </li>
              )
            })}
          </ul>
        </>
      )}

      {dialogOpen && (
        <Modal key={`${url.dialog}-${url.id}`} title={t(url.dialog === 'new' ? 'dialog.new' : 'dialog.edit')} onClose={closeDialog}>
          <BudgetForm
            budget={url.dialog === 'edit' ? editedBudget : undefined}
            cats={cats.filter((c) => !c.parentCategoryId)}
            budgets={budgets}
            monthLabel={monthLabel}
            onSave={handleSave}
            onClose={closeDialog}
          />
        </Modal>
      )}
    </div>
  )
}
