import type { CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import CategoryIcon from '../../components/shared/CategoryIcon'
import type { DashboardData } from '../../api/dashboard'
import { money, shortDate } from './format'
import { EMPTY_CHART, TX_LIST, TX_DESC, TX_META, TX_AMOUNT_INCOME, TX_AMOUNT_EXPENSE } from './txClasses'

// Compact rows, lower than those of the dialogs: nothing here can be clicked. The inside of the text block is in dashboard-page.css.
const ROW = 'cl-dash-tx flex items-center gap-[0.625rem] p-[0.3125rem_0] leading-[1.35] [border-bottom:1px_solid_var(--c-border)] last:[border-bottom:0]'
const ICON = 'cl-dash-tx-icon grid h-[28px] w-[28px] flex-none place-items-center rounded-md [color:var(--tx-color)] [background:color-mix(in_srgb,var(--tx-color)_14%,transparent)]'
const INFO = 'cl-dash-tx-info min-w-0 flex-auto'

/** The latest transactions of the shown account. Rows are plain information, not links, so they carry no hover effect. */
export default function RecentCard({ transactions, accountName }: { transactions: DashboardData['recentTransactions']; accountName?: string }) {
  const { t } = useTranslation('dashboard')
  return (
    <section className="cl-card cl-card-pad cl-dash-recent flex min-w-0 flex-col" data-hint="dash-recent" aria-labelledby="dash-recent-title">
      <h2 id="dash-recent-title" className="cl-card-title">
        <span className="material-icons" aria-hidden>receipt_long</span>
        {accountName ? t('recent.titleFor', { name: accountName }) : t('recent.title')}
      </h2>
      {transactions.length > 0 ? (
        <ul className={TX_LIST}>
          {transactions.map((tx) => (
            <li key={tx.id} className={ROW} style={{ '--tx-color': tx.category?.color ?? 'var(--c-text-3)' } as CSSProperties}>
              <span className={ICON} aria-hidden>
                <CategoryIcon icon={tx.category?.icon ?? 'receipt'} size={14} />
              </span>
              <span className={INFO}>
                <span className={TX_DESC}>{tx.description}</span>
                <span className={TX_META}>{shortDate(tx.date)}{tx.category?.name ? ` · ${tx.category.name}` : ''}</span>
                {tx.notes && <span className={TX_META}>{tx.notes}</span>}
              </span>
              <span className={tx.type === 'Income' ? TX_AMOUNT_INCOME : TX_AMOUNT_EXPENSE}>
                {tx.type === 'Income' ? '+' : '−'}{money(tx.amount)}
              </span>
            </li>
          ))}
        </ul>
      ) : (
        <p className={EMPTY_CHART}>{t('recent.empty')}</p>
      )}
    </section>
  )
}
