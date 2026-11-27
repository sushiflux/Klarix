import { useTranslation } from 'react-i18next'
import { ArrowLeft, Lock, PencilSimple, Plus, SquaresFour, Trash } from '@phosphor-icons/react'
import type { Category, CategoryWithChildren } from '../../api/categories'
import CategoryIcon from '../../components/shared/CategoryIcon'

/** Fixed entries (defaults, or categories of another account) cannot be changed or deleted: the server refuses it, so the UI says so up front. */
function LockedChip({ name }: { name: string }) {
  const { t } = useTranslation('categories')
  return (
    <span className="cl-cm-locked">
      <Lock size={13} aria-hidden />
      {t('locked.chip')}
      <span className="cl-sr-only">{t('locked.text', { name })}</span>
    </span>
  )
}

function RowActions({ cat, onEdit, onDelete }: { cat: Category; onEdit: (c: Category) => void; onDelete: (c: Category) => void }) {
  const { t } = useTranslation('categories')
  return (
    <div className="cl-cm-actions">
      <button type="button" className="cl-cm-act" aria-label={t('actions.editCategory', { name: cat.name })} onClick={() => onEdit(cat)}>
        <PencilSimple size={18} aria-hidden />
      </button>
      <button type="button" className="cl-cm-act cl-cm-act--danger" aria-label={t('actions.deleteCategory', { name: cat.name })} onClick={() => onDelete(cat)}>
        <Trash size={18} aria-hidden />
      </button>
    </div>
  )
}

interface ParentsProps {
  groups: CategoryWithChildren[]
  selectedId: number | null
  isLocked: (c: Category) => boolean
  onSelect: (id: number) => void
  onAdd: () => void
  onEdit: (c: Category) => void
  onDelete: (c: Category) => void
}

/** Left column: main categories as rows of the same height, however many children they have. The selected row carries the accent line on its left edge. */
export function ParentList({ groups, selectedId, isLocked, onSelect, onAdd, onEdit, onDelete }: ParentsProps) {
  const { t } = useTranslation('categories')
  return (
    <section className="cl-card cl-cm-panel" data-hint="categories-parents" aria-labelledby="cl-cm-parents-title">
      <h2 id="cl-cm-parents-title" className="cl-cm-panel-title"><SquaresFour size={15} aria-hidden /> {t('parents.title')}</h2>
      <button type="button" className="cl-cm-add cl-add-accent" data-hint="categories-add-parent" onClick={onAdd}>
        <Plus size={18} aria-hidden />
        {t('parents.add')}
      </button>
      <ul className="cl-cm-list">
        {groups.map((cat) => {
          const selected = cat.id === selectedId
          return (
            <li key={cat.id} className="cl-cm-row" data-selected={selected || undefined}>
              <button type="button" className="cl-cm-row-main" aria-current={selected ? 'true' : undefined} aria-label={t('parents.select', { name: cat.name })} onClick={() => onSelect(cat.id)}>
                <span className="cl-cm-tile" style={{ background: cat.color + '22' }}>
                  <CategoryIcon icon={cat.icon} color={cat.color} size={17} />
                </span>
                <span className="cl-cm-name">{cat.name}</span>
                {cat.children.length > 0 && <span className="cl-cm-count" aria-hidden>{cat.children.length}</span>}
              </button>
              {isLocked(cat) ? <LockedChip name={cat.name} /> : <RowActions cat={cat} onEdit={onEdit} onDelete={onDelete} />}
            </li>
          )
        })}
      </ul>
    </section>
  )
}

interface SubsProps {
  parent: CategoryWithChildren | undefined
  isLocked: (c: Category) => boolean
  canAddTo: (c: Category) => boolean
  onAdd: (parentId: number) => void
  onEdit: (c: Category) => void
  onDelete: (c: Category) => void
}

/** Right column: the children of the selected main category. Not clickable as a whole, so it does not look like it. */
export function SubPanel({ parent, isLocked, canAddTo, onAdd, onEdit, onDelete }: SubsProps) {
  const { t } = useTranslation('categories')
  if (!parent) {
    return (
      <section className="cl-card cl-cm-panel cl-cm-panel--empty" data-hint="categories-subs">
        <ArrowLeft size={20} aria-hidden />
        <p>{t('subs.empty')}</p>
      </section>
    )
  }
  const addAllowed = canAddTo(parent)
  return (
    <section className="cl-card cl-cm-panel" data-hint="categories-subs" aria-labelledby="cl-cm-subs-title">
      <div className="cl-cm-panel-head">
        <span className="cl-cm-tile cl-cm-tile--lg" style={{ background: parent.color + '22' }}>
          <CategoryIcon icon={parent.icon} color={parent.color} size={20} />
        </span>
        <div className="cl-cm-panel-head-text">
          <h2 id="cl-cm-subs-title" className="cl-cm-panel-name">{parent.name}</h2>
          <div className="cl-cm-panel-sub">{parent.children.length === 0 ? t('subs.none') : t('subs.count', { count: parent.children.length })}</div>
        </div>
      </div>
      <button type="button" className="cl-cm-add cl-add-accent" data-hint="categories-add-sub" disabled={!addAllowed} aria-describedby={addAllowed ? undefined : 'cl-cm-add-sub-note'} onClick={() => onAdd(parent.id)}>
        <Plus size={18} aria-hidden />
        {t('subs.add')}
      </button>
      {!addAllowed && <p id="cl-cm-add-sub-note" className="cl-cm-note">{t('subs.addLocked', { name: parent.name })}</p>}
      <ul className="cl-cm-list">
        {parent.children.map((child) => (
          <li key={child.id} className="cl-cm-row cl-cm-row--static">
            <div className="cl-cm-row-main cl-cm-row-main--static">
              <span className="cl-cm-tile cl-cm-tile--sm" style={{ background: child.color + '22' }}>
                <CategoryIcon icon={child.icon} color={child.color} size={15} />
              </span>
              <span className="cl-cm-name">{child.name}</span>
            </div>
            {isLocked(child) ? <LockedChip name={child.name} /> : <RowActions cat={child} onEdit={onEdit} onDelete={onDelete} />}
          </li>
        ))}
      </ul>
    </section>
  )
}
