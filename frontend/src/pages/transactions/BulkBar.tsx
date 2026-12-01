import { useTranslation } from 'react-i18next'
import { Trash2, X } from 'lucide-react'
import CategorySelect from '../../components/shared/CategorySelect'
import LoadingButton from '../../components/controls/LoadingButton'
import Tip from '../../components/Layout/Tip'
import type { Cat } from './shared'
import { TX_ACT, TX_CHECK } from './classes'

// The bar keeps its height whether something is selected or not; selected, it turns into the primary tint
const BULK = 'cl-tx-bulk flex min-h-16 flex-wrap items-center gap-3 rounded-sm p-[0.625rem_1rem] mb-3 [background:var(--c-surface)] [border:1px_solid_var(--c-border)]'
const BULK_ACTIVE = 'cl-tx-bulk cl-tx-bulk--active flex min-h-16 flex-wrap items-center gap-3 rounded-sm p-[0.625rem_1rem] mb-3 [background:var(--c-primary-l)] [border:1px_solid_var(--c-primary)]'
const COUNT = 'cl-bulk-count flex-none text-[0.875rem] [font-weight:600] text-text-2'
const COUNT_ACTIVE = 'cl-bulk-count flex-none text-[0.875rem] [font-weight:600] text-text'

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
    <div className={active ? BULK_ACTIVE : BULK}>
      <label className={TX_CHECK}>
        <input
          type="checkbox"
          checked={allSelected}
          ref={(el) => { if (el) el.indeterminate = active && !allSelected }}
          onChange={onToggleAll}
          disabled={shownCount === 0}
          aria-label={allSelected ? t('table.deselectAll') : t('table.selectAll')}
        />
      </label>
      <span className={active ? COUNT_ACTIVE : COUNT} aria-live="polite">{active ? t('bulk.selected', { count: selectedCount }) : t('bulk.none')}</span>
      <div className="cl-tx-bulk-actions flex flex-auto flex-wrap items-center justify-end gap-3 [&[inert]]:[visibility:hidden]" aria-hidden={!active} inert={!active}>
        <div className="cl-tx-bulk-cat max-w-[260px] min-w-0 flex-[1_1_14rem]">
          <CategorySelect value={null} categories={categories} placeholder={t('bulk.categoryPlaceholder')} onChange={onCategory} onCategoryCreated={onCategoryCreated} />
        </div>
        {canDelete && (
          <LoadingButton className="cl-btn cl-btn-danger" loading={working} onClick={onDelete}>
            <Trash2 size={14} aria-hidden /> {t('bulk.delete')}
          </LoadingButton>
        )}
        <Tip label={t('bulk.clear')} side="top">
          <button type="button" className={TX_ACT} aria-label={t('bulk.clear')} onClick={onClear}><X size={16} aria-hidden /></button>
        </Tip>
      </div>
    </div>
  )
}
