import type { CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import CategoryIcon from '../../components/shared/CategoryIcon'
import type { DashboardData } from '../../api/dashboard'
import { money, shortDate } from './format'
import { EMPTY_CHART, TX_LIST, TX_ROW, TX_ICON, TX_INFO, TX_DESC, TX_META, TX_AMOUNT_INCOME, TX_AMOUNT_EXPENSE } from './txClasses'

/** The latest transactions of the shown account. Rows are plain information, not links, so they carry no hover effect. */
export default function RecentCard({ transactions, accountName }: { transactions: DashboardData['recentTransactions']; accountName?: string }) {
  const { t } = useTranslation('dashboard')
  return (
    <section className="cl-card cl-card-pad cl-dash-recent relative min-h-[320px] min-w-0" data-hint="dash-recent" aria-labelledby="dash-recent-title">
      <div className="cl-dash-recent-inner absolute inset-6 flex min-h-0 flex-col to-1000:static to-1000:max-h-[32rem]">
        <h2 id="dash-recent-title" className="cl-card-title">
          <span className="material-icons" aria-hidden>receipt_long</span>
          {accountName ? t('recent.titleFor', { name: accountName }) : t('recent.title')}
        </h2>
        {transactions.length > 0 ? (
          <ul className={TX_LIST + ' cl-scroll min-h-0 flex-auto overflow-y-auto'}>
            {transactions.map((tx) => (
              <li key={tx.id} className={TX_ROW} style={{ '--tx-color': tx.category?.color ?? 'var(--c-text-3)' } as CSSProperties}>
                <span className={TX_ICON} aria-hidden>
                  <CategoryIcon icon={tx.category?.icon ?? 'receipt'} size={16} />
                </span>
                <span className={TX_INFO}>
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
      </div>
    </section>
  )
}
