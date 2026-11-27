import { useTranslation } from 'react-i18next'
import type { WhatsNewCategory } from '../../api/whatsNew'

/** The one category badge of the app (What's new, changelog lists). The word is always visible, colour only supports it. */
export default function CategoryBadge({ category }: { category: WhatsNewCategory }) {
  const { t } = useTranslation('dialogs')
  return <span className="cl-badge-cat" data-category={category}>{t(`whatsNew.category.${category}`)}</span>
}
