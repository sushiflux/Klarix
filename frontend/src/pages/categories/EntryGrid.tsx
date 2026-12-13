import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { PencilSimple, Plus } from '@phosphor-icons/react'
import CornerAction from '../../components/controls/CornerAction'
import { CM_TILE_LG } from './classes'

export interface Entry {
  id: number
  name: string
  icon: string
  color: string
}

interface Props<T extends Entry> {
  items: T[]
  addLabel: string
  /** "Zahlungsart „X“ bearbeiten" / "... löschen": the label names the object. */
  editLabel: (name: string) => string
  deleteLabel: (name: string) => string
  renderIcon: (item: T) => ReactNode
  onAdd: () => void
  onEdit: (item: T) => void
  onDelete: (item: T) => void
  hint: string
}

/**
 * Card grid for payment methods and lenders. "Neu" is the first card of the grid. The one action that removes a card (trash) sits in the
 * corner tab of its top-right corner, so it does not appear again in the card: only "Bearbeiten" is left at the bottom.
 */
export default function EntryGrid<T extends Entry>({ items, addLabel, editLabel, deleteLabel, renderIcon, onAdd, onEdit, onDelete, hint }: Props<T>) {
  const { t } = useTranslation('categories')
  return (
    <ul className="cl-cm-grid m-0 grid grid-cols-[repeat(auto-fill,minmax(min(260px,100%),1fr))] gap-[0.875rem] p-0 [list-style:none]" data-hint={hint}>
      <li>
        <button type="button" className="cl-cm-add-card cl-add-accent flex h-full min-h-[120px] w-full items-center justify-center gap-2 rounded-md text-[0.875rem] [font-family:inherit]" onClick={onAdd}>
          <Plus size={20} aria-hidden />
          {addLabel}
        </button>
      </li>
      {items.map((item) => (
        <li key={item.id} className="cl-card cl-cm-item cl-tabbed relative flex min-w-0 flex-col gap-2 p-[1rem_1.125rem]">
          <CornerAction kind="delete" label={deleteLabel(item.name)} onClick={() => onDelete(item)} />
          <div className="cl-cm-item-head flex min-w-0 items-center gap-3 pr-[calc(var(--cl-tab)_-_0.375rem)]">
            <span className={CM_TILE_LG} style={{ background: item.color + '22' }}>{renderIcon(item)}</span>
            <span className="cl-cm-item-name min-w-0 text-[0.95rem] text-text wrap-anywhere [font-weight:600]">{item.name}</span>
          </div>
          <div className="cl-cm-item-foot mt-auto flex items-center justify-between gap-2">
            <span className="cl-cm-item-color inline-flex items-center gap-[0.4rem] text-[0.78rem] text-text-2 [font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace]">
              <span className="cl-dot" style={{ background: item.color }} />
              <span>{item.color}</span>
            </span>
            <button type="button" className="cl-cm-text-btn inline-flex min-h-(--target) cursor-pointer items-center gap-[0.4rem] rounded-sm p-[0_0.75rem] text-text-2 [background:transparent] [border:none] hover:text-text hover:[background:var(--c-surface-2)]" aria-label={editLabel(item.name)} onClick={() => onEdit(item)}>
              <PencilSimple size={16} aria-hidden />
              {t('actions.edit')}
            </button>
          </div>
        </li>
      ))}
    </ul>
  )
}
