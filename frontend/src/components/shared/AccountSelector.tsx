import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import Segmented from '../controls/Segmented'
import type { AccountSelection } from '../../hooks/useAccountSelection'
import '../../styles/account-selector.css'

interface Props {
  /** The shared selection of the page (`useAccountSelection()`), so the page and the bar read the same value. */
  selection: AccountSelection
  /** Marks the bar for the live helper (`useScreenHints`). */
  hint?: string
  /** Page-specific buttons on the right (Dashboard: balance settings, sync). */
  actions?: ReactNode
}

/**
 * The account choice in one connected bar: the accounts in the order they were created, "Alle Konten" always last. The same bar and
 * the same CSS class (`cl-dash-accounts`) on every page that filters by account. With a single account there is nothing to choose,
 * so the bar of accounts is not shown (only the page's own `actions`, if any).
 */
export default function AccountSelector({ selection, hint, actions }: Props) {
  const { t } = useTranslation('shared')
  const { accounts, ready, canChoose, selectedId, select } = selection
  if (!ready || accounts.length === 0) return null
  if (!canChoose && !actions) return null
  return (
    <div className="cl-dash-accounts" data-hint={hint}>
      {canChoose && (
        <Segmented
          ariaLabel={t('accountSelector.label')}
          value={selectedId === null ? 'all' : String(selectedId)}
          onChange={(v) => select(v === 'all' ? null : Number(v))}
          options={[
            ...accounts.map((s) => ({
              value: String(s.account.id),
              label: s.account.name,
              icon: <span className="cl-dash-dot" style={{ background: s.account.color }} aria-hidden />,
            })),
            { value: 'all', label: t('accountSelector.all') },
          ]}
        />
      )}
      {actions && <div className="cl-dash-accounts-actions">{actions}</div>}
    </div>
  )
}
