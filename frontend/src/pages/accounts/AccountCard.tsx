import { useTranslation } from 'react-i18next'
import { ArrowsClockwise, CheckCircle, Clock, PencilSimple, Star, WarningCircle, WifiHigh } from '@phosphor-icons/react'
import type { AccountSummary } from '../../api/accounts'
import type { BankConnectionAccountDto } from '../../api/bankConnections'
import CornerAction from '../../components/controls/CornerAction'
import { formatDateTime, formatNumber } from '../../i18n/format'

/** A bank-linked account together with the id of the connection that serves it (needed to start a sync). */
export type FlatBankAccount = BankConnectionAccountDto & { connectionId: number }

interface Props {
  summary: AccountSummary
  bankAccount?: FlatBankAccount
  /** The sync of this card is running. */
  syncing: boolean
  /** Any sync is running (only one at a time). */
  syncBusy: boolean
  /** Only the first card carries the `data-hint` marks of the live helper. */
  hinted: boolean
  onSync: () => void
  onEdit: () => void
  onDelete: () => void
  onShowError: () => void
}

const money = (n: number) => formatNumber(n, { style: 'currency', currency: 'EUR', maximumFractionDigits: 2 })

/**
 * One account. Honest card: it is not clickable itself; the actions are the sync and edit buttons, and the trash can sits in the
 * corner notch. The account colour is a thin accent line on the left edge.
 */
export default function AccountCard({ summary, bankAccount, syncing, syncBusy, hinted, onSync, onEdit, onDelete, onShowError }: Props) {
  const { t } = useTranslation('accounts')
  const { account: a, balance } = summary
  // Including pending and upcoming bookings (pendingAmount covers both, see BankSyncService.SyncOneAccountAsync) so the card agrees
  // with the dashboard balance tile; without the recurring forecast, which is a prediction and not a figure reported by the bank.
  const shown = (summary.bankBalance ?? (a.currentBalance ?? 0) + balance) + (summary.pendingAmount ?? 0)
  const status = bankAccount?.syncStatus

  return (
    <div
      className="cl-account-card cl-notched"
      style={{ ['--account-color' as string]: a.color }}
      data-hint={hinted ? 'account-card' : undefined}
    >
      <span className="cl-account-line" aria-hidden />
      <CornerAction kind="delete" label={t('card.delete', { name: a.name })} onClick={onDelete} />
      <div className="cl-account-body">
        <div className="cl-account-header cl-notch-clear">
          <div className="cl-account-name">
            <span className="cl-account-name-text">{a.name}</span>
            {a.isDefault && (
              <span className="cl-account-default">
                <Star size={13} weight="fill" aria-hidden />
                <span className="cl-sr-only">{t('card.defaultAccount')}</span>
              </span>
            )}
          </div>
          <div className="cl-account-type">{t(`types.${a.type}`)}</div>
        </div>

        <div
          className="cl-account-balance"
          style={{ color: shown >= 0 ? 'var(--c-income)' : 'var(--c-expense)' }}
          data-hint={hinted ? 'account-balance' : undefined}
        >
          {money(shown)}
        </div>

        <div className="cl-account-footer">
          <div className="cl-account-status">
            {bankAccount && (
              <>
                {status === 'Error' ? (
                  <WarningCircle size={14} weight="fill" className="cl-account-status-icon cl-account-status-icon--error" aria-hidden />
                ) : status === 'Success' ? (
                  <CheckCircle size={14} weight="fill" className="cl-account-status-icon cl-account-status-icon--ok" aria-hidden />
                ) : status === 'Running' ? (
                  <Clock size={14} className="cl-account-status-icon" aria-hidden />
                ) : (
                  <WifiHigh size={14} className="cl-account-status-icon" aria-hidden />
                )}
                <span>
                  {status === 'Error'
                    ? t('card.syncFailed')
                    : status === 'Running'
                      ? t('card.syncRunning')
                      : bankAccount.lastSync
                        ? t('card.lastSync', { date: formatDateTime(bankAccount.lastSync) })
                        : t('card.neverSynced')}
                </span>
                {status === 'Error' && bankAccount.lastError && (
                  <button type="button" className="cl-text-btn" onClick={onShowError}>{t('card.showError')}</button>
                )}
              </>
            )}
          </div>
          <div className="cl-account-actions">
            {bankAccount && (
              <button
                type="button"
                className="cl-icon-btn"
                aria-label={t('card.sync', { name: a.name })}
                disabled={syncBusy}
                onClick={onSync}
                data-hint={hinted ? 'account-sync' : undefined}
              >
                <ArrowsClockwise size={18} className={syncing ? 'cl-spin' : ''} aria-hidden />
              </button>
            )}
            <button
              type="button"
              className="cl-icon-btn"
              aria-label={t('card.edit', { name: a.name })}
              onClick={onEdit}
              data-hint={hinted ? 'account-edit' : undefined}
            >
              <PencilSimple size={18} aria-hidden />
            </button>
          </div>
        </div>
      </div>
    </div>
  )
}
