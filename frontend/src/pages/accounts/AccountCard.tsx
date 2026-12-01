import { useTranslation } from 'react-i18next'
import { ArrowsClockwise, CheckCircle, Clock, PencilSimple, Star, WarningCircle, WifiHigh } from '@phosphor-icons/react'
import type { AccountSummary } from '../../api/accounts'
import type { BankConnectionAccountDto } from '../../api/bankConnections'
import CornerAction from '../../components/controls/CornerAction'
import { formatDateTime, formatNumber } from '../../i18n/format'
import { ACCOUNT_STATUS, STATUS_ICON, STATUS_ICON_ERROR, STATUS_ICON_OK } from './accountClasses'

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
      className="cl-account-card cl-notched flex min-h-[200px] flex-col"
      style={{ ['--account-color' as string]: a.color }}
      data-hint={hinted ? 'account-card' : undefined}
    >
      <span className="cl-account-line pointer-events-none absolute top-[calc(var(--cl-notch-bw)*-1)] bottom-[calc(var(--cl-notch-bw)*-1)] left-[calc(var(--cl-notch-bw)*-1)] w-[4px] [border-radius:var(--cl-notch-r)_0_0_var(--cl-notch-r)] [background:var(--account-color,var(--c-border-strong))]" aria-hidden />
      <CornerAction kind="delete" label={t('card.delete', { name: a.name })} onClick={onDelete} />
      <div className="cl-account-body flex min-w-0 flex-1 flex-col p-[0_1.25rem_0.5rem_1.5rem]">
        <div className="cl-account-header cl-notch-clear mb-2 min-w-0 pt-5">
          <div className="cl-account-name flex items-center gap-[0.4rem] text-[0.95rem] text-text [font-weight:600]">
            <span className="cl-account-name-text min-w-0 wrap-anywhere">{a.name}</span>
            {a.isDefault && (
              <span className="cl-account-default inline-flex flex-none text-warning">
                <Star size={13} weight="fill" aria-hidden />
                <span className="cl-sr-only">{t('card.defaultAccount')}</span>
              </span>
            )}
          </div>
          <div className="cl-account-type mt-[0.2rem] text-[0.78rem] text-text-2">{t(`types.${a.type}`)}</div>
        </div>

        <div
          className="cl-account-balance mt-auto pt-3 text-[1.6rem] wrap-anywhere [font-weight:600] [line-height:1.15]"
          style={{ color: shown >= 0 ? 'var(--c-income)' : 'var(--c-expense)' }}
          data-hint={hinted ? 'account-balance' : undefined}
        >
          {money(shown)}
        </div>

        <div className="cl-account-footer mt-1 flex min-h-(--target) items-center justify-between gap-2">
          <div className={ACCOUNT_STATUS}>
            {bankAccount && (
              <>
                {status === 'Error' ? (
                  <WarningCircle size={14} weight="fill" className={STATUS_ICON_ERROR} aria-hidden />
                ) : status === 'Success' ? (
                  <CheckCircle size={14} weight="fill" className={STATUS_ICON_OK} aria-hidden />
                ) : status === 'Running' ? (
                  <Clock size={14} className={STATUS_ICON} aria-hidden />
                ) : (
                  <WifiHigh size={14} className={STATUS_ICON} aria-hidden />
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
                  <button type="button" className="cl-text-btn my-[-0.75rem] min-h-(--target) cursor-pointer rounded-sm p-[0_0.25rem] text-primary-text [background:transparent] [border:none] [text-decoration:underline] [text-underline-offset:2px] hover:[background:var(--c-surface-2)]" onClick={onShowError}>{t('card.showError')}</button>
                )}
              </>
            )}
          </div>
          <div className="cl-account-actions mr-[-0.5rem] flex flex-none">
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
