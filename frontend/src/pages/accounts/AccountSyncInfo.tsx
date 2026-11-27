import { useTranslation } from 'react-i18next'
import { CheckCircle, Clock } from '@phosphor-icons/react'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { formatDateTime } from '../../i18n/format'
import type { FlatBankAccount } from './AccountCard'
import { syncFailure } from './syncError'

/** Sync state of a bank-linked account for the edit dialog; a failure shows the stored server message complete and copyable. */
export default function AccountSyncInfo({ bankAccount }: { bankAccount: FlatBankAccount }) {
  const { t } = useTranslation('accounts')
  const s = bankAccount.syncStatus

  if (s === 'Error') {
    return <ErrorNotice error={syncFailure(bankAccount.lastError, undefined, bankAccount.lastErrorCode)} title={t('edit.syncFailedTitle')} />
  }
  return (
    <div className="cl-account-status">
      {s === 'Success' ? (
        <CheckCircle size={14} weight="fill" className="cl-account-status-icon cl-account-status-icon--ok" aria-hidden />
      ) : (
        <Clock size={14} className="cl-account-status-icon" aria-hidden />
      )}
      <span>
        {s === 'Running'
          ? t('card.syncRunning')
          : bankAccount.lastSync
            ? t('card.lastSync', { date: formatDateTime(bankAccount.lastSync) })
            : t('card.neverSynced')}
      </span>
    </div>
  )
}
