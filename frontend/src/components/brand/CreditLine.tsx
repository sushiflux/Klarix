import { useTranslation } from 'react-i18next'

// The one credit line of the product. German UI: "Mit ♥ gemacht", every other language: "Made with ♥". The heart is green and
// readable in every theme (token --c-heart; on a fixed dark panel the caller sets --c-heart to a lighter green). No place name.
export default function CreditLine({ className }: { className?: string }) {
  const { t } = useTranslation('frame')
  const before = t('credit.before')
  const after = t('credit.after')
  return (
    <span className={'cl-credit' + (className ? ' ' + className : '')}>
      {before && <span>{before}</span>}
      <span className="cl-credit-heart" aria-label={t('credit.heart')} role="img">{'\u2665'}</span>
      {after && <span>{after}</span>}
    </span>
  )
}
