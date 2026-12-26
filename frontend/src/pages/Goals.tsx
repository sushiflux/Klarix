import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Plus, PiggyBank } from 'lucide-react'
import * as goalsApi from '../api/goals'
import type { Goal, GoalInput } from '../api/goals'
import Modal from '../components/shared/Modal'
import AccountSelector from '../components/shared/AccountSelector'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useConfirm, useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import { useDevMode } from '../context/DevModeContext'
import { MOCK_GOALS } from '../dev/mockData'
import { accountNameOf, filterByAccount } from './goals/accountScope'
import { useAccountScope } from './goals/useAccountScope'
import { useToday } from './goals/clock'
import { fmt, fmtFull } from './goals/money'
import { useDialogParams } from './goals/useDialogParams'
import { EMPTY_ICON, EMPTY_STATE, EMPTY_TEXT, EMPTY_TITLE, ITEM_GRID_GOALS, LOADING_BLOCK, PAGE_NOTICE } from './goals/classes'
import GoalCard from './goals/GoalCard'
import GoalForm from './goals/GoalForm'
import DepositForm from './goals/DepositForm'

const SCREEN_HINTS: ScreenHints = {
  screen: 'goals',
  steps: [
    { id: 'account', target: 'goals-account', titleKey: 'goals:hints.account.title', bodyKey: 'goals:hints.account.body' },
    { id: 'add', target: 'goals-add', titleKey: 'goals:hints.add.title', bodyKey: 'goals:hints.add.body' },
    { id: 'stats', target: 'goals-stats', titleKey: 'goals:hints.stats.title', bodyKey: 'goals:hints.stats.body' },
    { id: 'card', target: 'goals-card', titleKey: 'goals:hints.card.title', bodyKey: 'goals:hints.card.body' },
    { id: 'deposit', target: 'goals-deposit', titleKey: 'goals:hints.deposit.title', bodyKey: 'goals:hints.deposit.body' },
  ],
}

export default function Goals() {
  const { t } = useTranslation('goals')
  const { isMockActive } = useDevMode()
  const confirm = useConfirm()
  const inform = useInform()
  const today = useToday()
  const { dialog, id, open, close } = useDialogParams('goal')
  useScreenHints(SCREEN_HINTS)

  // The account choice is shared with Dashboard, Transactions and Budget; the list holds the goals of that account plus the goals without one
  const accountSelection = useAccountScope()
  const { accounts, ready, selectedId } = accountSelection

  const [fetched, setFetched] = useState<Goal[] | null>(null)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [reloadKey, setReloadKey] = useState(0)

  useEffect(() => {
    if (isMockActive || !ready) return
    let cancelled = false
    goalsApi.getAll(selectedId)
      .then(data => { if (!cancelled) { setFetched(data); setLoadError(null) } })
      .catch(err => { if (!cancelled) setLoadError(err) })
    return () => { cancelled = true }
  }, [isMockActive, reloadKey, ready, selectedId])

  const goals = isMockActive ? filterByAccount(MOCK_GOALS, selectedId) : fetched
  const loading = goals === null && loadError === null
  const reload = () => setReloadKey(k => k + 1)

  // Dialog and item come from the URL, so F5 keeps them. A dialog for an item that does not exist (any more) is dropped.
  const target = id === null ? null : goals?.find(g => g.id === id) ?? null
  const dialogValid = dialog === 'new' || ((dialog === 'edit' || dialog === 'deposit') && target !== null)
  const staleDialog = dialog !== null && goals !== null && !dialogValid
  useEffect(() => {
    if (staleDialog) close()
  }, [staleDialog, close])

  const handleSave = async (d: GoalInput) => {
    if (dialog === 'edit' && target) await goalsApi.update(target.id, d)
    else await goalsApi.create(d)
    reload()
  }

  const handleDeposit = async (amount: number) => {
    if (!target) return
    await goalsApi.deposit(target.id, amount)
    reload()
  }

  const handleDelete = async (goal: Goal) => {
    const ok = await confirm({
      title: t('delete.title'),
      message: t('delete.message', { name: goal.name, amount: fmtFull(goal.currentAmount) }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await goalsApi.remove(goal.id)
      reload()
    } catch (err) {
      await inform({ title: t('delete.failed'), error: err, tone: 'error' })
    }
  }

  const list = goals ?? []
  const totalSaved = list.reduce((s, g) => s + g.currentAmount, 0)
  const totalTarget = list.reduce((s, g) => s + g.targetAmount, 0)
  const doneCount = list.filter(g => g.currentAmount >= g.targetAmount).length
  const totalProgress = totalTarget > 0 ? Math.min((totalSaved / totalTarget) * 100, 100) : 0
  const firstOpenId = list.find(g => g.currentAmount < g.targetAmount)?.id

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">
            {list.length > 0
              ? t('subtitle', { done: doneCount, count: list.length, saved: fmt(totalSaved), target: fmt(totalTarget) })
              : t('subtitleEmpty')}
          </div>
        </div>
      </div>

      <AccountSelector selection={accountSelection} hint="goals-account" />

      {loadError != null && (
        <div className={PAGE_NOTICE}>
          <ErrorNotice error={loadError} title={t('loadFailed')} onRetry={reload} />
        </div>
      )}

      {loading ? (
        <div className={LOADING_BLOCK}><div className="cl-spinner" /></div>
      ) : list.length === 0 ? (
        loadError === null && (
          <div className={EMPTY_STATE}>
            <PiggyBank size={48} strokeWidth={1.25} className={EMPTY_ICON} aria-hidden />
            <div className={EMPTY_TITLE}>{t('empty.title')}</div>
            <div className={EMPTY_TEXT}>{t('empty.text')}</div>
            <button type="button" className="cl-btn cl-add-accent" onClick={() => open('new')} data-hint="goals-add">
              <Plus size={15} aria-hidden /> {t('empty.add')}
            </button>
          </div>
        )
      ) : (
        <>
          <div className="cl-grid-4" data-hint="goals-stats">
            <div className="cl-stat cl-stat--sm">
              <div className="cl-stat-top">
                <span className="cl-stat-label">{t('stats.saved.label')}</span>
                <div className="cl-stat-icon green"><span className="material-icons" aria-hidden>savings</span></div>
              </div>
              <div className="cl-stat-body">
                <div className="cl-stat-value">{fmt(totalSaved)}</div>
                <div className="cl-stat-sub">{t('stats.saved.sub', { count: list.length })}</div>
              </div>
            </div>

            <div className="cl-stat cl-stat--sm">
              <div className="cl-stat-top">
                <span className="cl-stat-label">{t('stats.target.label')}</span>
                <div className="cl-stat-icon blue"><span className="material-icons" aria-hidden>flag</span></div>
              </div>
              <div className="cl-stat-body">
                <div className="cl-stat-value">{fmt(totalTarget)}</div>
                <div className="cl-stat-sub">{t('stats.target.sub')}</div>
              </div>
            </div>

            <div className="cl-stat cl-stat--sm">
              <div className="cl-stat-top">
                <span className="cl-stat-label">{t('stats.done.label')}</span>
                <div className="cl-stat-icon amber"><span className="material-icons" aria-hidden>emoji_events</span></div>
              </div>
              <div className="cl-stat-body">
                <div className="cl-stat-value">{doneCount} / {list.length}</div>
                <div className="cl-stat-sub">{t('stats.done.sub', { count: list.length - doneCount })}</div>
              </div>
            </div>

            <div className="cl-stat cl-stat--sm">
              <div className="cl-stat-top">
                <span className="cl-stat-label">{t('stats.progress.label')}</span>
                <div className="cl-stat-icon green"><span className="material-icons" aria-hidden>percent</span></div>
              </div>
              <div className="cl-stat-body">
                <div className="cl-stat-value">{totalProgress.toFixed(0)} %</div>
                <div className="cl-stat-sub">{t('stats.progress.sub')}</div>
              </div>
            </div>
          </div>

          <div className={ITEM_GRID_GOALS}>
            {list.map((g, i) => (
              <GoalCard key={g.id} goal={g} today={today} accountName={accountNameOf(accounts, g.accountId)}
                hintCard={i === 0} hintDeposit={g.id === firstOpenId}
                onEdit={() => open('edit', g.id)}
                onDelete={() => handleDelete(g)}
                onDeposit={() => open('deposit', g.id)} />
            ))}
            <button type="button" className="cl-goal-add-card cl-add-accent min-h-[120px] flex flex-col items-center justify-center gap-2 rounded-md text-[0.85rem]" onClick={() => open('new')} data-hint="goals-add">
              <Plus size={28} strokeWidth={1.5} aria-hidden />
              <span>{t('addTile')}</span>
            </button>
          </div>
        </>
      )}

      {dialogValid && (dialog === 'new' || dialog === 'edit') && (
        <Modal title={dialog === 'new' ? t('form.newTitle') : t('form.editTitle')} onClose={close}>
          <GoalForm goal={dialog === 'edit' ? target ?? undefined : undefined} accounts={accounts} usedColors={goals?.map(g => g.color) ?? []} onSave={handleSave} onClose={close} />
        </Modal>
      )}

      {dialogValid && dialog === 'deposit' && target && (
        <Modal title={t('deposit.title', { name: target.name })} onClose={close}>
          <DepositForm goal={target} onDeposit={handleDeposit} onClose={close} />
        </Modal>
      )}
    </div>
  )
}
