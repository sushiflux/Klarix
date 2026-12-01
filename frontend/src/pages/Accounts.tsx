import { useCallback, useEffect, useState } from 'react'
import { useSearchParams } from 'react-router'
import { useUrlPatch } from '../hooks/useUrlParams'
import { useTranslation } from 'react-i18next'
import { Plus } from '@phosphor-icons/react'
import * as accApi from '../api/accounts'
import * as bankApi from '../api/bankConnections'
import type { AccountInput, AccountSummary } from '../api/accounts'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useConfirm, useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import { useDevMode } from '../context/DevModeContext'
import { useAccountsPresence } from '../context/AccountsContext'
import { MOCK_ACCOUNTS } from '../dev/mockData'
import BankConnectionSetup from './BankConnectionSetup'
import AccountCard, { type FlatBankAccount } from './accounts/AccountCard'
import AccountEditModal from './accounts/AccountEditModal'
import SyncDialog from './accounts/SyncDialog'
import { syncFailure } from './accounts/syncError'
import { useBankSync } from './accounts/useBankSync'

const SCREEN_HINTS: ScreenHints = {
  screen: 'accounts',
  steps: [
    { id: 'add', target: 'account-add', titleKey: 'accounts:hints.add.title', bodyKey: 'accounts:hints.add.body' },
    { id: 'card', target: 'account-card', titleKey: 'accounts:hints.card.title', bodyKey: 'accounts:hints.card.body' },
    { id: 'balance', target: 'account-balance', titleKey: 'accounts:hints.balance.title', bodyKey: 'accounts:hints.balance.body' },
    { id: 'sync', target: 'account-sync', titleKey: 'accounts:hints.sync.title', bodyKey: 'accounts:hints.sync.body' },
    { id: 'edit', target: 'account-edit', titleKey: 'accounts:hints.edit.title', bodyKey: 'accounts:hints.edit.body' },
  ],
}

const fetchAll = () => Promise.all([accApi.getAll(), bankApi.getAll()])

// Open dialog and its target live in the URL (?dialog=add | ?dialog=edit&account=<id>, the setup step in &step=), so F5 keeps the view.
export default function Accounts() {
  const { t } = useTranslation('accounts')
  useScreenHints(SCREEN_HINTS)
  const confirm = useConfirm()
  const inform = useInform()
  const { isMockActive } = useDevMode()
  const { refresh: refreshAccountsPresence } = useAccountsPresence()
  const [params] = useSearchParams()
  const patchUrl = useUrlPatch()
  const sync = useBankSync()

  const [loaded, setLoaded] = useState<AccountSummary[]>([])
  const [bankConnections, setBankConnections] = useState<bankApi.BankConnection[]>([])
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<unknown>(null)

  const applyLoaded = useCallback(([personal, banks]: Awaited<ReturnType<typeof fetchAll>>) => {
    setLoaded(Array.isArray(personal) ? personal : [])
    setBankConnections(Array.isArray(banks) ? banks : [])
    setLoadError(null)
    setLoading(false)
    // The sidebar locks the rows that need an account while none exists (see AppLayout/Sidebar); every caller of load() (create, delete,
    // first load) keeps the global presence up to date this way.
    refreshAccountsPresence()
  }, [refreshAccountsPresence])

  const applyFailed = useCallback((err: unknown) => {
    setLoadError(err)
    setLoading(false)
  }, [])

  /** Reloads the list after a change (create, edit, delete, sync). */
  const load = useCallback(async () => {
    try {
      applyLoaded(await fetchAll())
    } catch (err) {
      applyFailed(err)
    }
  }, [applyLoaded, applyFailed])

  useEffect(() => {
    if (isMockActive) return
    let cancelled = false
    fetchAll().then(
      (result) => { if (!cancelled) applyLoaded(result) },
      (err: unknown) => { if (!cancelled) applyFailed(err) },
    )
    return () => { cancelled = true }
  }, [isMockActive, applyLoaded, applyFailed])

  const summaries = isMockActive ? MOCK_ACCOUNTS : loaded
  const showLoading = loading && !isMockActive

  const dialog = params.get('dialog')
  const editId = Number(params.get('account'))
  const editAcc = dialog === 'edit' ? summaries.find((s) => s.account.id === editId) : undefined

  // Opening adds a history entry (the back button closes the dialog); closing replaces it
  const openDialog = (kind: 'add' | 'edit', accountId?: number) =>
    patchUrl({ dialog: kind, account: accountId === undefined ? null : String(accountId), step: null }, { replace: false })
  const closeDialog = () => patchUrl({ dialog: null, account: null, step: null })

  // Every bank-linked account with the id of its connection (one connection serves practically one account)
  const flatBankAccounts: FlatBankAccount[] = bankConnections.flatMap((bc) => bc.accounts.map((a) => ({ ...a, connectionId: bc.id })))
  const bankAccountOf = (accountId: number) => flatBankAccounts.find((b) => b.accountId === accountId)

  const quickSync = async (connId: number) => {
    const result = await sync.start(connId)
    // A finished sync (also a failed one) changes the stored state of the card; only a cancel leaves it as it was
    if (result.ok || !result.cancelled) await load()
  }

  const handleSave = async (data: AccountInput, balance: number, balanceChanged: boolean) => {
    if (!editAcc) return
    try {
      await accApi.update(editAcc.account.id, data)
      if (balanceChanged) await accApi.updateBalance(editAcc.account.id, balance - editAcc.balance)
    } finally {
      await load()
    }
  }

  const handleDelete = async (s: AccountSummary) => {
    const name = s.account.name
    const ok = await confirm({
      title: t('delete.title', { name }),
      message: t('delete.message', { name }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await accApi.remove(s.account.id)
    } catch (err) {
      await inform({ title: t('delete.failed', { name }), error: err })
    }
    await load()
  }

  const addCard = (
    <button type="button" className="cl-account-add-card cl-add-accent flex min-h-[200px] flex-col items-center justify-center gap-[0.4rem] rounded-card text-[0.85rem]" onClick={() => openDialog('add')} data-hint="account-add">
      <Plus size={24} aria-hidden />
      <span>{t('add')}</span>
    </button>
  )

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">{t('subtitle')}</div>
        </div>
      </div>

      {loadError != null && <ErrorNotice className="cl-account-load-error mb-4" error={loadError} title={t('loadFailed')} onRetry={() => void load()} />}

      {showLoading ? (
        <div className="cl-account-loading flex h-[300px] items-center justify-center" role="status">
          <div className="cl-spinner" aria-hidden />
          <span className="cl-sr-only">{t('loading')}</span>
        </div>
      ) : (
        <div className="cl-account-grid grid grid-cols-[repeat(auto-fit,minmax(min(340px,100%),1fr))] [align-items:start] gap-6">
          {summaries.map((s, i) => {
            const bankAcc = bankAccountOf(s.account.id)
            const syncing = bankAcc !== undefined && sync.state.connId === bankAcc.connectionId && sync.state.phase !== 'idle' && sync.state.phase !== 'error'
            return (
              <AccountCard
                key={s.account.id}
                summary={s}
                bankAccount={bankAcc}
                syncing={syncing}
                syncBusy={sync.state.phase !== 'idle'}
                hinted={i === 0}
                onSync={() => bankAcc && void quickSync(bankAcc.connectionId)}
                onEdit={() => openDialog('edit', s.account.id)}
                onDelete={() => void handleDelete(s)}
                onShowError={() => void inform({
                  title: t('card.syncFailed'),
                  error: syncFailure(bankAcc?.lastError, undefined, bankAcc?.lastErrorCode),
                })}
              />
            )
          })}
          {addCard}
        </div>
      )}

      {editAcc && (
        <AccountEditModal summary={editAcc} bankAccount={bankAccountOf(editAcc.account.id)} onSave={handleSave} onClose={closeDialog} />
      )}
      {dialog === 'add' && (
        <BankConnectionSetup
          onClose={closeDialog}
          onCreated={() => void load()}
          onDone={() => { closeDialog(); void load() }}
        />
      )}
      {sync.state.phase !== 'idle' && (
        <SyncDialog
          state={sync.state}
          onSubmitTan={(tan) => void sync.submitTan(tan)}
          onCancel={sync.cancel}
          onRetry={() => { if (sync.state.connId !== null) void quickSync(sync.state.connId) }}
        />
      )}
    </div>
  )
}
