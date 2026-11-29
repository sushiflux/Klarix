import { useTranslation } from 'react-i18next'
import { ArrowsClockwise, SlidersHorizontal } from '@phosphor-icons/react'
import LoadingButton from '../../components/controls/LoadingButton'
import AccountSelector from '../../components/shared/AccountSelector'
import type { AccountSelection } from '../../hooks/useAccountSelection'

interface Props {
  selection: AccountSelection
  onOpenBalanceSettings: () => void
  /** Number of bank connections the sync button would start (0 hides it). */
  syncCount: number
  syncing: boolean
  onSync: () => void
}

/** The shared account bar with the Dashboard's own buttons: the balance settings and the bank sync of the shown scope. */
export default function AccountBar({ selection, onOpenBalanceSettings, syncCount, syncing, onSync }: Props) {
  const { t } = useTranslation('dashboard')
  return (
    <AccountSelector
      selection={selection}
      hint="dash-accounts"
      actions={
        <>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onOpenBalanceSettings}>
            <SlidersHorizontal size={16} aria-hidden />
            {t('accounts.balanceSettings')}
          </button>
          {syncCount > 0 && (
            <LoadingButton className="cl-btn cl-btn-ghost" loading={syncing} onClick={onSync}>
              <ArrowsClockwise size={16} aria-hidden />
              {selection.selectedId === null && syncCount > 1 ? t('accounts.syncAll') : t('accounts.sync')}
            </LoadingButton>
          )}
        </>
      }
    />
  )
}
