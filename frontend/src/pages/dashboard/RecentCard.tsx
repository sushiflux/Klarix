import type { CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import CategoryIcon from '../../components/shared/CategoryIcon'
import type { DashboardData } from '../../api/dashboard'
import { money, shortDate } from './format'

/** The latest transactions of the shown account. Rows are plain information, not links, so they carry no hover effect. */
export default function RecentCard({ transactions, accountName }: { transactions: DashboardData['recentTransactions']; accountName?: string }) {
  const { t } = useTranslation('dashboard')
  return (
    <section className="cl-card cl-card-pad cl-dash-recent" data-hint="dash-recent" aria-labelledby="dash-recent-title">
      <div className="cl-dash-recent-inner">
        <h2 id="dash-recent-title" className="cl-card-title">
          <span className="material-icons" aria-hidden>receipt_long</span>
          {accountName ? t('recent.titleFor', { name: accountName }) : t('recent.title')}
        </h2>
        {transactions.length > 0 ? (
          <ul className="cl-dash-tx-list cl-scroll">
            {transactions.map((tx) => (
              <li key={tx.id} className="cl-dash-tx" style={{ '--tx-color': tx.category?.color ?? 'var(--c-text-3)' } as CSSProperties}>
                <span className="cl-dash-tx-icon" aria-hidden>
                  <CategoryIcon icon={tx.category?.icon ?? 'receipt'} size={16} />
                </span>
                <span className="cl-dash-tx-info">
                  <span className="cl-dash-tx-desc">{tx.description}</span>
                  <span className="cl-dash-tx-meta">{shortDate(tx.date)}{tx.category?.name ? ` · ${tx.category.name}` : ''}</span>
                  {tx.notes && <span className="cl-dash-tx-meta">{tx.notes}</span>}
                </span>
                <span className={`cl-dash-tx-amount ${tx.type === 'Income' ? 'income' : 'expense'}`}>
                  {tx.type === 'Income' ? '+' : '−'}{money(tx.amount)}
                </span>
              </li>
            ))}
          </ul>
        ) : (
          <p className="cl-dash-empty-chart">{t('recent.empty')}</p>
        )}
      </div>
    </section>
  )
}
