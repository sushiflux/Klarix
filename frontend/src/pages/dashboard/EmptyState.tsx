import { Link } from 'react-router'
import { useTranslation } from 'react-i18next'

/** Shown instead of the figures while no account exists: a calm explanation and the one action that fixes it. */
export default function EmptyState() {
  const { t } = useTranslation('dashboard')
  return (
    <section className="cl-card cl-card-pad cl-dash-empty flex flex-col items-start gap-3" aria-labelledby="dash-empty-title" data-hint="dash-empty">
      <span className="cl-dash-empty-icon grid h-[44px] w-[44px] place-items-center rounded-md text-primary-text [background:color-mix(in_srgb,var(--c-action)_12%,var(--c-surface))]" aria-hidden>
        <span className="material-icons">account_balance_wallet</span>
      </span>
      <h2 id="dash-empty-title" className="cl-dash-empty-title text-[1.125rem] text-heading [font-weight:600]">{t('empty.title')}</h2>
      <p className="cl-dash-empty-text max-w-[62ch] text-[0.9rem] text-text-2 [line-height:1.6]">{t('empty.text')}</p>
      <Link to="/accounts" className="cl-btn cl-btn-primary">{t('empty.action')}</Link>
    </section>
  )
}
