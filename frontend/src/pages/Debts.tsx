import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Plus, CreditCard } from 'lucide-react'
import * as debtsApi from '../api/debts'
import * as lendersApi from '../api/lenders'
import type { Debt, DebtInput } from '../api/debts'
import type { Lender } from '../api/lenders'
import Modal from '../components/shared/Modal'
import AccountSelector from '../components/shared/AccountSelector'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useConfirm, useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import { useDevMode } from '../context/DevModeContext'
import { MOCK_DEBTS } from '../dev/mockData'
import { accountNameOf, filterByAccount } from './goals/accountScope'
import { useAccountScope } from './goals/useAccountScope'
import { useToday } from './goals/clock'
import { fmt, fmtFull, fmtPercent } from './goals/money'
import { useDialogParams } from './goals/useDialogParams'
import { EMPTY_ICON, EMPTY_STATE, EMPTY_TEXT, EMPTY_TITLE, ITEM_GRID_DEBTS, LOADING_BLOCK, PAGE_NOTICE } from './goals/classes'
import DebtCard from './debts/DebtCard'
import DebtForm from './debts/DebtForm'
import PayForm from './debts/PayForm'


const SCREEN_HINTS: ScreenHints = {
  screen: 'debts',
  steps: [
    { id: 'account', target: 'debts-account', titleKey: 'debts:hints.account.title', bodyKey: 'debts:hints.account.body' },
    { id: 'add', target: 'debts-add', titleKey: 'debts:hints.add.title', bodyKey: 'debts:hints.add.body' },
    { id: 'stats', target: 'debts-stats', titleKey: 'debts:hints.stats.title', bodyKey: 'debts:hints.stats.body' },
    { id: 'card', target: 'debts-card', titleKey: 'debts:hints.card.title', bodyKey: 'debts:hints.card.body' },
    { id: 'pay', target: 'debts-pay', titleKey: 'debts:hints.pay.title', bodyKey: 'debts:hints.pay.body' },
  ],
}

interface Loaded { debts: Debt[]; lenders: Lender[] }

export default function Debts() {
  const { t } = useTranslation('debts')
  const { isMockActive } = useDevMode()
  const confirm = useConfirm()
  const inform = useInform()
  const today = useToday()
  const { dialog, id, open, close } = useDialogParams('debt')
  useScreenHints(SCREEN_HINTS)

  // The account choice is shared with Dashboard, Transactions and Budget; the list holds the loans of that account plus the loans without one
  const accountSelection = useAccountScope()
  const { accounts, ready, selectedId } = accountSelection

  const [fetched, setFetched] = useState<Loaded | null>(null)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [reloadKey, setReloadKey] = useState(0)

  useEffect(() => {
    if (isMockActive || !ready) return
    let cancelled = false
    Promise.all([debtsApi.getAll(selectedId), lendersApi.getAll()])
      .then(([debts, lenders]) => { if (!cancelled) { setFetched({ debts, lenders }); setLoadError(null) } })
      .catch(err => { if (!cancelled) setLoadError(err) })
    return () => { cancelled = true }
  }, [isMockActive, reloadKey, ready, selectedId])

  const data: Loaded | null = isMockActive ? { debts: filterByAccount(MOCK_DEBTS, selectedId), lenders: [] } : fetched
  const loading = data === null && loadError === null
  const debts = data?.debts ?? []
  const lenders = data?.lenders ?? []
  const reload = () => setReloadKey(k => k + 1)

  // Dialog and item come from the URL, so F5 keeps them. A dialog for an item that does not exist (any more) is dropped.
  const target = id === null ? null : debts.find(d => d.id === id) ?? null
  const dialogValid = dialog === 'new' || ((dialog === 'edit' || dialog === 'pay') && target !== null)
  const staleDialog = dialog !== null && data !== null && !dialogValid
  useEffect(() => {
    if (staleDialog) close()
  }, [staleDialog, close])

  const handleSave = async (d: DebtInput) => {
    if (dialog === 'edit' && target) await debtsApi.update(target.id, d)
    else await debtsApi.create(d)
    reload()
  }

  const handlePay = async (amount: number, isSpecial: boolean) => {
    if (!target) return
    await debtsApi.pay(target.id, amount, isSpecial)
    reload()
  }

  const handleDelete = async (debt: Debt) => {
    const ok = await confirm({
      title: t('delete.title'),
      message: t('delete.message', { name: debt.name, amount: fmtFull(debt.remainingAmount) }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await debtsApi.remove(debt.id)
      reload()
    } catch (err) {
      await inform({ title: t('delete.failed'), error: err, tone: 'error' })
    }
  }

  const active = debts.filter(d => d.remainingAmount > 0)
  const totalRemaining = debts.reduce((s, d) => s + d.remainingAmount, 0)
  const totalMonthly = active.reduce((s, d) => s + d.monthlyPayment, 0)
  const avgRate = active.length > 0 ? active.reduce((s, d) => s + d.interestRate, 0) / active.length : 0
  const firstActiveId = active[0]?.id

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">
            {debts.length > 0 ? t('subtitle', { count: active.length, amount: fmtFull(totalRemaining) }) : t('subtitleEmpty')}
          </div>
        </div>
      </div>

      <AccountSelector selection={accountSelection} hint="debts-account" />

      {loadError != null && (
        <div className={PAGE_NOTICE}>
          <ErrorNotice error={loadError} title={t('loadFailed')} onRetry={reload} />
        </div>
      )}

      {debts.length > 0 && (
        <div className="cl-grid-4" data-hint="debts-stats">
          <div className="cl-stat cl-stat--sm">
            <div className="cl-stat-top">
              <span className="cl-stat-label">{t('stats.remaining.label')}</span>
              <div className="cl-stat-icon red"><span className="material-icons" aria-hidden>account_balance</span></div>
            </div>
            <div className="cl-stat-body">
              <div className="cl-stat-value">{fmt(totalRemaining)}</div>
              <div className="cl-stat-sub">{t('stats.remaining.sub', { count: debts.length })}</div>
            </div>
          </div>

          <div className="cl-stat cl-stat--sm">
            <div className="cl-stat-top">
              <span className="cl-stat-label">{t('stats.monthly.label')}</span>
              <div className="cl-stat-icon amber"><span className="material-icons" aria-hidden>calendar_month</span></div>
            </div>
            <div className="cl-stat-body">
              <div className="cl-stat-value">{fmt(totalMonthly)}</div>
              <div className="cl-stat-sub">{t('stats.monthly.sub')}</div>
            </div>
          </div>

          <div className="cl-stat cl-stat--sm">
            <div className="cl-stat-top">
              <span className="cl-stat-label">{t('stats.active.label')}</span>
              <div className="cl-stat-icon blue"><span className="material-icons" aria-hidden>credit_score</span></div>
            </div>
            <div className="cl-stat-body">
              <div className="cl-stat-value">{active.length}</div>
              <div className="cl-stat-sub">{t('stats.active.sub', { count: debts.length - active.length })}</div>
            </div>
          </div>

          <div className="cl-stat cl-stat--sm">
            <div className="cl-stat-top">
              <span className="cl-stat-label">{t('stats.rate.label')}</span>
              <div className="cl-stat-icon green"><span className="material-icons" aria-hidden>percent</span></div>
            </div>
            <div className="cl-stat-body">
              <div className="cl-stat-value">{fmtPercent(avgRate)}</div>
              <div className="cl-stat-sub">{t('stats.rate.sub')}</div>
            </div>
          </div>
        </div>
      )}

      {loading ? (
        <div className={LOADING_BLOCK}><div className="cl-spinner" /></div>
      ) : debts.length === 0 ? (
        loadError === null && (
          <div className={EMPTY_STATE}>
            <CreditCard size={48} strokeWidth={1.25} className={EMPTY_ICON} aria-hidden />
            <div className={EMPTY_TITLE}>{t('empty.title')}</div>
            <div className={EMPTY_TEXT}>{t('empty.text')}</div>
            <button type="button" className="cl-btn cl-add-accent" onClick={() => open('new')} data-hint="debts-add">
              <Plus size={15} aria-hidden /> {t('empty.add')}
            </button>
          </div>
        )
      ) : (
        <div className={ITEM_GRID_DEBTS}>
          {debts.map((d, i) => (
            <DebtCard key={d.id} debt={d} today={today} accountName={accountNameOf(accounts, d.accountId)}
              hintCard={i === 0} hintPay={d.id === firstActiveId}
              onEdit={() => open('edit', d.id)}
              onDelete={() => handleDelete(d)}
              onPay={() => open('pay', d.id)} />
          ))}
          <button type="button" className="cl-debt-add-card cl-add-accent min-h-[280px] flex flex-col items-center justify-center gap-2 rounded-md text-[0.85rem]" onClick={() => open('new')} data-hint="debts-add">
            <Plus size={28} strokeWidth={1.5} aria-hidden />
            <span>{t('addTile')}</span>
          </button>
        </div>
      )}

      {dialogValid && (dialog === 'new' || dialog === 'edit') && (
        <Modal title={dialog === 'new' ? t('form.newTitle') : t('form.editTitle')} onClose={close}>
          <DebtForm debt={dialog === 'edit' ? target ?? undefined : undefined} lenders={lenders} accounts={accounts} usedColors={debts.map(d => d.color)} onSave={handleSave} onClose={close} />
        </Modal>
      )}

      {dialogValid && dialog === 'pay' && target && (
        <Modal title={t('pay.title', { name: target.name })} onClose={close}>
          <PayForm debt={target} onPay={handlePay} onClose={close} />
        </Modal>
      )}
    </div>
  )
}
