import { Link } from 'react-router'
import { useTranslation } from 'react-i18next'

/** Shown instead of the figures while no account exists: a calm explanation and the one action that fixes it. */
export default function EmptyState() {
  const { t } = useTranslation('dashboard')
  return (
    <section className="cl-card cl-card-pad cl-dash-empty" aria-labelledby="dash-empty-title" data-hint="dash-empty">
      <span className="cl-dash-empty-icon" aria-hidden>
        <span className="material-icons">account_balance_wallet</span>
      </span>
      <h2 id="dash-empty-title" className="cl-dash-empty-title">{t('empty.title')}</h2>
      <p className="cl-dash-empty-text">{t('empty.text')}</p>
      <Link to="/accounts" className="cl-btn cl-btn-primary">{t('empty.action')}</Link>
    </section>
  )
}
