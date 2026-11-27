import { useTranslation } from 'react-i18next'
import { Trash2, X } from 'lucide-react'
import CategorySelect from '../../components/shared/CategorySelect'
import LoadingButton from '../../components/controls/LoadingButton'
import Tip from '../../components/Layout/Tip'
import type { Cat } from './shared'

interface Props {
  shownCount: number
  selectedCount: number
  allSelected: boolean
  onToggleAll: () => void
  categories: Cat[]
  onCategory: (id: number | null) => void
  onCategoryCreated: (cat: Cat) => void
  canDelete: boolean
  working: boolean
  onDelete: () => void
  onClear: () => void
}

/**
 * Bulk bar above the list. It is always there with the same height (select-all and the count on the left, the actions appear
 * on the right once something is selected), so selecting rows never pushes the list down.
 */
export default function BulkBar({ shownCount, selectedCount, allSelected, onToggleAll, categories, onCategory, onCategoryCreated, canDelete, working, onDelete, onClear }: Props) {
  const { t } = useTranslation('transactions')
  const active = selectedCount > 0
  return (
    <div className={`cl-tx-bulk${active ? ' cl-tx-bulk--active' : ''}`}>
      <label className="cl-tx-check">
        <input
          type="checkbox"
          checked={allSelected}
          ref={(el) => { if (el) el.indeterminate = active && !allSelected }}
          onChange={onToggleAll}
          disabled={shownCount === 0}
          aria-label={allSelected ? t('table.deselectAll') : t('table.selectAll')}
        />
      </label>
      <span className="cl-bulk-count" aria-live="polite">{active ? t('bulk.selected', { count: selectedCount }) : t('bulk.none')}</span>
      <div className="cl-tx-bulk-actions" aria-hidden={!active} inert={!active}>
        <div className="cl-tx-bulk-cat">
          <CategorySelect value={null} categories={categories} placeholder={t('bulk.categoryPlaceholder')} onChange={onCategory} onCategoryCreated={onCategoryCreated} />
        </div>
        {canDelete && (
          <LoadingButton className="cl-btn cl-btn-danger" loading={working} onClick={onDelete}>
            <Trash2 size={14} aria-hidden /> {t('bulk.delete')}
          </LoadingButton>
        )}
        <Tip label={t('bulk.clear')} side="top">
          <button type="button" className="cl-tx-act" aria-label={t('bulk.clear')} onClick={onClear}><X size={16} aria-hidden /></button>
        </Tip>
      </div>
    </div>
  )
}
