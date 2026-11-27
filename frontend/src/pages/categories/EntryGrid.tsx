import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { PencilSimple, Plus } from '@phosphor-icons/react'
import CornerAction from '../../components/controls/CornerAction'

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
 * notch of its top-right corner, so it does not appear again in the card: only "Bearbeiten" is left at the bottom.
 */
export default function EntryGrid<T extends Entry>({ items, addLabel, editLabel, deleteLabel, renderIcon, onAdd, onEdit, onDelete, hint }: Props<T>) {
  const { t } = useTranslation('categories')
  return (
    <ul className="cl-cm-grid" data-hint={hint}>
      <li>
        <button type="button" className="cl-cm-add-card cl-add-accent" onClick={onAdd}>
          <Plus size={20} aria-hidden />
          {addLabel}
        </button>
      </li>
      {items.map((item) => (
        <li key={item.id} className="cl-card cl-cm-item cl-notched">
          <CornerAction kind="delete" label={deleteLabel(item.name)} onClick={() => onDelete(item)} />
          <div className="cl-cm-item-head">
            <span className="cl-cm-tile cl-cm-tile--lg" style={{ background: item.color + '22' }}>{renderIcon(item)}</span>
            <span className="cl-cm-item-name">{item.name}</span>
          </div>
          <div className="cl-cm-item-foot">
            <span className="cl-cm-item-color">
              <span className="cl-dot" style={{ background: item.color }} />
              <span>{item.color}</span>
            </span>
            <button type="button" className="cl-cm-text-btn" aria-label={editLabel(item.name)} onClick={() => onEdit(item)}>
              <PencilSimple size={16} aria-hidden />
              {t('actions.edit')}
            </button>
          </div>
        </li>
      ))}
    </ul>
  )
}
