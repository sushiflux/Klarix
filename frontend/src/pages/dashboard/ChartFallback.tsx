import { useTranslation } from 'react-i18next'

/** Stands in while the chart library is being fetched. */
export default function ChartFallback() {
  const { t } = useTranslation('dashboard')
  return (
    <div className="cl-chart cl-chart--loading relative flex min-h-[220px] min-w-0 flex-auto items-center justify-center" role="status">
      <span className="cl-spinner" aria-hidden />
      <span className="cl-sr-only">{t('chart.loading')}</span>
    </div>
  )
}
