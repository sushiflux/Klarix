import { useTranslation } from 'react-i18next'
import { BookOpen } from 'lucide-react'
import { useLanguage } from '../../hooks/useLanguage'
import { manualHref } from './helperConfig'
import './manualLink.css'

/**
 * "Open manual" at the end of a tour: the manual of the UI language at the screen's chapter (`screen` null = its first page).
 * Opens in a new tab and keeps the tour where it is. Renders nothing when no manual is configured.
 */
export default function ManualLink({ screen }: { screen: string | null }) {
  const { t } = useTranslation('helper')
  const { language } = useLanguage()
  const href = manualHref(screen, language)
  if (!href) return null
  return (
    <a className="cl-helper-manual" href={href} target="_blank" rel="noopener noreferrer">
      <BookOpen size={16} aria-hidden />
      <span>{t('hints.manual')}</span>
    </a>
  )
}
