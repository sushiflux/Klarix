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
import { useUrlParams } from '../hooks/useUrlParams'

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
  actual > planned ? 'over' : planned > 0 && (actual / planned) * 100 > WARN_PERCENT ? 'warn' : 'ok'

export default function Budget() {
  const { t } = useTranslation('budget')
  const confirm = useConfirm()
  const inform = useInform()
  useScreenHints(SCREEN_HINTS)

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
    } catch (err) {
      await inform({ title: t('errors.delete', { name }), error: err, tone: 'error' })
    }
  }

  const dialogOpen = !loading && (url.dialog === 'new' || (url.dialog === 'edit' && editedBudget !== undefined))

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title">{t('title')}</h1>
          <div className="cl-page-sub">{t('subtitle', { month: monthLabel })}</div>
        </div>
      </div>

      <AccountSelector selection={accountSelection} hint="budget-account" />

      {loadError != null && (
        <div className="cl-bd-notice"><ErrorNotice error={loadError} title={t('errors.load')} onRetry={retry} /></div>
      )}

      {loading ? (
        <div className="cl-bd-loading"><div className="cl-spinner" role="status" aria-label={t('loading')} /></div>
      ) : loadError != null ? null : budgets.length === 0 ? (
        <div className="cl-card cl-bd-empty">
          <Wallet size={40} aria-hidden />
          <div className="cl-bd-empty-title">{t('empty.title', { month: monthLabel })}</div>
          <div className="cl-bd-empty-text">{t('empty.text')}</div>
          <button type="button" className="cl-btn cl-add-accent" data-hint="budget-add" onClick={() => setUrl({ dialog: 'new', id: '' })}>
            <Plus size={16} aria-hidden /> {t('add')}
          </button>
        </div>
      ) : (
        <>
          <div className="cl-bd-kpis" data-hint="budget-kpis">
            <div className="cl-bd-kpi">
              <div className="cl-bd-kpi-label">{t('kpi.planned')}</div>
              <div className="cl-bd-kpi-value">{money(totalPlanned)}</div>
              <div className="cl-bd-kpi-sub">{t('kpi.plannedSub')}</div>
            </div>
            <div className="cl-bd-kpi">
              <div className="cl-bd-kpi-label">{t('kpi.actual')}</div>
              <div className="cl-bd-kpi-value">{money(totalActual)}</div>
              <div className="cl-bd-kpi-sub">{canChoose && selected ? t('kpi.actualSubFor', { name: selected.account.name }) : t('kpi.actualSub')}</div>
            </div>
            <div className="cl-bd-kpi" data-tone={isOver ? 'over' : 'ok'}>
              <div className="cl-bd-kpi-label">{t('kpi.remaining')}</div>
              <div className="cl-bd-kpi-value">{money(remaining)}</div>
              <div className="cl-bd-kpi-sub">{isOver ? t('kpi.over') : t('kpi.available')}</div>
            </div>
          </div>

          <ul className="cl-bd-grid" data-hint="budget-cards">
            <li>
              <button type="button" className="cl-bd-add cl-add-accent" data-hint="budget-add" onClick={() => setUrl({ dialog: 'new', id: '' })}>
                <Plus size={28} aria-hidden />
                <span>{t('add')}</span>
              </button>
            </li>
            {budgets.map((b, i) => {
              const name = b.category?.name ?? t('card.unknownCategory')
              const percent = b.plannedAmount > 0 ? (b.actual / b.plannedAmount) * 100 : 0
              const status = statusOf(b.actual, b.plannedAmount)
              return (
                <li key={b.id} className="cl-bd-card cl-notched" data-status={status}>
                  <CornerAction kind="delete" label={t('card.delete', { name })} onClick={() => handleDelete(b)} />
                  <div className="cl-bd-card-head">
                    <span className="cl-bd-tile" style={{ background: (b.category?.color ?? 'var(--c-primary)') + '22', color: b.category?.color ?? 'var(--c-primary-text)' }}>
                      <CategoryIcon icon={b.category?.icon ?? 'category'} size={18} />
                    </span>
                    <span className="cl-bd-card-name">{name}</span>
                  </div>

                  <div className="cl-bd-spent">
                    <span className="cl-bd-spent-value">{money(b.actual)}</span>
                    <span className="cl-bd-spent-label">{t('card.spent')}</span>
                  </div>

                  <div
                    className="cl-bd-bar"
                    role="progressbar"
                    aria-label={t('card.progress', { name })}
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={Math.min(Math.round(percent), 100)}
                    aria-valuetext={t('card.of', { percent: Math.round(percent), planned: money(b.plannedAmount) })}
                    data-hint={i === 0 ? 'budget-progress' : undefined}
                  >
                    <div className="cl-bd-bar-fill" style={{ width: `${Math.min(percent, 100).toFixed(1)}%` }} />
                  </div>
                  <div className="cl-bd-line">
                    <span className="cl-bd-line-of">{t('card.of', { percent: Math.round(percent), planned: money(b.plannedAmount) })}</span>
                    <span className="cl-bd-line-diff">
                      {status === 'over' ? t('card.overBy', { amount: money(b.actual - b.plannedAmount) }) : t('card.free', { amount: money(b.plannedAmount - b.actual) })}
                    </span>
                  </div>

                  <div className="cl-bd-foot">
                    <div className="cl-bd-meta">
                      <span className="cl-bd-meta-label">{t('card.planned')}</span>
                      <span className="cl-bd-meta-value">{money(b.plannedAmount)}</span>
                    </div>
                    <div className="cl-bd-meta">
                      <span className="cl-bd-meta-label">{t('card.status')}</span>
                      <span className="cl-bd-meta-value cl-bd-status">{t(`status.${status}`)}</span>
                    </div>
                    <button type="button" className="cl-bd-edit" aria-label={t('card.edit', { name })} onClick={() => setUrl({ dialog: 'edit', id: String(b.id) })}>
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
