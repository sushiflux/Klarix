import { useTranslation } from 'react-i18next'
import Modal from '../../components/shared/Modal'
import SyncProgress from './SyncProgress'
import { BANK_ACTIONS } from './accountClasses'
import type { SyncState } from './useBankSync'

interface Props {
  state: SyncState
  onSubmitTan: (tan: string) => void
  /** Stops watching the sync and closes the dialog (the X, Esc and the button all do this). */
  onCancel: () => void
  onRetry: () => void
}

/** The quick sync of an account card: progress, confirmation request or the complete failure, in one dialog. */
export default function SyncDialog({ state, onSubmitTan, onCancel, onRetry }: Props) {
  const { t } = useTranslation('bank')
  const failed = state.phase === 'error'
  return (
    <Modal title={t('sync.title')} onClose={onCancel} width="480px">
      <div className="cl-bank-dialog flex flex-col gap-[0.875rem]">
        <SyncProgress state={state} onSubmitTan={onSubmitTan} onRetry={failed ? onRetry : undefined} />
        <div className={BANK_ACTIONS}>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onCancel}>{failed ? t('sync.close') : t('sync.cancel')}</button>
        </div>
      </div>
    </Modal>
  )
}
