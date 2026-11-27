import { useTranslation } from 'react-i18next'
import { ArrowsClockwise, SlidersHorizontal } from '@phosphor-icons/react'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import type { AccountSummary } from '../../api/accounts'

interface Props {
  accounts: AccountSummary[]
  /** Selected account id, null = all accounts. */
  selectedId: number | null
  onSelect: (id: number | null) => void
  onOpenBalanceSettings: () => void
  /** Number of bank connections the sync button would start (0 hides it). */
  syncCount: number
  syncing: boolean
  onSync: () => void
}

/** Account choice (one connected bar), the balance settings and the bank sync of the shown scope. */
export default function AccountBar({ accounts, selectedId, onSelect, onOpenBalanceSettings, syncCount, syncing, onSync }: Props) {
  const { t } = useTranslation('dashboard')
  return (
    <div className="cl-dash-accounts" data-hint="dash-accounts">
      <Segmented
        ariaLabel={t('accounts.label')}
        value={selectedId === null ? 'all' : String(selectedId)}
        onChange={(v) => onSelect(v === 'all' ? null : Number(v))}
        options={[
          { value: 'all', label: t('accounts.all') },
          ...accounts.map((s) => ({
            value: String(s.account.id),
            label: s.account.name,
            icon: <span className="cl-dash-dot" style={{ background: s.account.color }} aria-hidden />,
          })),
        ]}
      />
      <div className="cl-dash-accounts-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onOpenBalanceSettings}>
          <SlidersHorizontal size={16} aria-hidden />
          {t('accounts.balanceSettings')}
        </button>
        {syncCount > 0 && (
          <LoadingButton className="cl-btn cl-btn-ghost" loading={syncing} onClick={onSync}>
            <ArrowsClockwise size={16} aria-hidden />
            {selectedId === null && syncCount > 1 ? t('accounts.syncAll') : t('accounts.sync')}
          </LoadingButton>
        )}
      </div>
    </div>
  )
}
