import { useTranslation } from 'react-i18next'
import { ArrowLeft, Lock, PencilSimple, Plus, SquaresFour, Trash } from '@phosphor-icons/react'
import type { Category, CategoryWithChildren } from '../../api/categories'
import CategoryIcon from '../../components/shared/CategoryIcon'
import { CM_TILE, CM_TILE_LG, CM_TILE_SM } from './classes'

// Panels, rows and row actions. A selected main category (data-selected, its accent line stays CSS) has a filled row, a bolder
// name, a lighter count and lighter hover fills on its actions; the rows of subcategories are static (no hover).
const PANEL = 'cl-card cl-cm-panel flex min-w-0 gap-3 p-5 flex-col'
const PANEL_EMPTY = 'cl-card cl-cm-panel flex min-w-0 gap-3 p-5 cl-cm-panel--empty min-h-[96px] flex-row items-center text-text-2'
const PANEL_TITLE = 'cl-cm-panel-title m-0 flex items-center gap-2 text-[0.72rem] text-text-2 uppercase [font-weight:600] [letter-spacing:0.07em]'
const ADD = 'cl-cm-add cl-add-accent flex min-h-(--target) w-full items-center justify-center gap-2 rounded-sm p-[0.5rem_0.75rem] text-[0.875rem] [font-family:inherit] disabled:cursor-not-allowed disabled:[opacity:0.55] disabled:[transform:none] motion-reduce:[transition:none]'
const LIST = 'cl-cm-list m-0 flex flex-col gap-[0.125rem] p-0 [list-style:none]'
const ROW = 'cl-cm-row relative flex min-h-(--target) items-center overflow-hidden rounded-sm hover:[background:var(--c-surface-2)]'
const ROW_SELECTED = 'cl-cm-row relative flex min-h-(--target) items-center overflow-hidden rounded-sm [background:var(--c-surface-2)] hover:[background:var(--c-surface-2)]'
const ROW_STATIC = 'cl-cm-row cl-cm-row--static relative flex min-h-(--target) items-center overflow-hidden rounded-sm'
const ROW_MAIN = 'cl-cm-row-main cursor-pointer flex min-h-(--target) min-w-0 flex-[1_1_auto] items-center gap-3 rounded-sm p-[0.25rem_0.5rem_0.25rem_0.875rem] text-left text-text [background:none] [border:none] [font:inherit]'
const ROW_MAIN_STATIC = 'cl-cm-row-main cl-cm-row-main--static cursor-default flex min-h-(--target) min-w-0 flex-[1_1_auto] items-center gap-3 rounded-sm p-[0.25rem_0.5rem_0.25rem_0.875rem] text-left text-text [background:none] [border:none] [font:inherit]'
const NAME = 'cl-cm-name min-w-0 flex-[1_1_auto] text-[0.9rem] wrap-anywhere [font-weight:500]'
const NAME_SELECTED = 'cl-cm-name min-w-0 flex-[1_1_auto] text-[0.9rem] wrap-anywhere [font-weight:600]'
const COUNT = 'cl-cm-count min-w-6 flex-none rounded-badge p-[0.1rem_0.45rem] text-center text-[0.72rem] text-text-2 [font-weight:600] [background:var(--c-surface-2)]'
const COUNT_SELECTED = 'cl-cm-count min-w-6 flex-none rounded-badge p-[0.1rem_0.45rem] text-center text-[0.72rem] text-text-2 [font-weight:600] [background:var(--c-surface)]'
const ACT = 'cl-cm-act inline-flex h-(--target) w-(--target) cursor-pointer items-center justify-center rounded-sm text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] motion-reduce:[transition:none] hover:text-text hover:[background:var(--c-surface-2)]'
const ACT_SELECTED = 'cl-cm-act inline-flex h-(--target) w-(--target) cursor-pointer items-center justify-center rounded-sm text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] motion-reduce:[transition:none] hover:text-text hover:[background:var(--c-surface)]'
const ACT_DANGER = 'cl-cm-act cl-cm-act--danger inline-flex h-(--target) w-(--target) cursor-pointer items-center justify-center rounded-sm text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] motion-reduce:[transition:none] hover:text-expense hover:[background:var(--c-expense-bg)]'
const ACT_DANGER_SELECTED = 'cl-cm-act cl-cm-act--danger inline-flex h-(--target) w-(--target) cursor-pointer items-center justify-center rounded-sm text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] motion-reduce:[transition:none] hover:text-expense hover:[background:var(--c-surface)]'

/** Fixed entries (defaults, or categories of another account) cannot be changed or deleted: the server refuses it, so the UI says so up front. */
function LockedChip({ name }: { name: string }) {
  const { t } = useTranslation('categories')
  return (
    <span className="cl-cm-locked m-[0_0.75rem] inline-flex flex-none items-center gap-[0.3rem] text-[0.75rem] text-text-2 [font-weight:500]">
      <Lock size={13} aria-hidden />
      {t('locked.chip')}
      <span className="cl-sr-only">{t('locked.text', { name })}</span>
    </span>
  )
}

/** Edit and delete; inside the selected main category's row the hover fill is lighter. */
function RowActions({ cat, selected = false, onEdit, onDelete }: { cat: Category; selected?: boolean; onEdit: (c: Category) => void; onDelete: (c: Category) => void }) {
  const { t } = useTranslation('categories')
  return (
    <div className="cl-cm-actions flex flex-none">
      <button type="button" className={selected ? ACT_SELECTED : ACT} aria-label={t('actions.editCategory', { name: cat.name })} onClick={() => onEdit(cat)}>
        <PencilSimple size={18} aria-hidden />
      </button>
      <button type="button" className={selected ? ACT_DANGER_SELECTED : ACT_DANGER} aria-label={t('actions.deleteCategory', { name: cat.name })} onClick={() => onDelete(cat)}>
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
    <section className={PANEL} data-hint="categories-parents" aria-labelledby="cl-cm-parents-title">
      <h2 id="cl-cm-parents-title" className={PANEL_TITLE}><SquaresFour size={15} aria-hidden /> {t('parents.title')}</h2>
      <button type="button" className={ADD} data-hint="categories-add-parent" onClick={onAdd}>
        <Plus size={18} aria-hidden />
        {t('parents.add')}
      </button>
      <ul className={LIST}>
        {groups.map((cat) => {
          const selected = cat.id === selectedId
          return (
            <li key={cat.id} className={selected ? ROW_SELECTED : ROW} data-selected={selected || undefined}>
              <button type="button" className={ROW_MAIN} aria-current={selected ? 'true' : undefined} aria-label={t('parents.select', { name: cat.name })} onClick={() => onSelect(cat.id)}>
                <span className={CM_TILE} style={{ background: cat.color + '22' }}>
                  <CategoryIcon icon={cat.icon} color={cat.color} size={17} />
                </span>
                <span className={selected ? NAME_SELECTED : NAME}>{cat.name}</span>
                {cat.children.length > 0 && <span className={selected ? COUNT_SELECTED : COUNT} aria-hidden>{cat.children.length}</span>}
              </button>
              {isLocked(cat) ? <LockedChip name={cat.name} /> : <RowActions cat={cat} selected={selected} onEdit={onEdit} onDelete={onDelete} />}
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
      <section className={PANEL_EMPTY} data-hint="categories-subs">
        <ArrowLeft size={20} aria-hidden />
        <p className="m-0 text-[0.875rem]">{t('subs.empty')}</p>
      </section>
    )
  }
  const addAllowed = canAddTo(parent)
  return (
    <section className={PANEL} data-hint="categories-subs" aria-labelledby="cl-cm-subs-title">
      <div className="cl-cm-panel-head flex items-center gap-3">
        <span className={CM_TILE_LG} style={{ background: parent.color + '22' }}>
          <CategoryIcon icon={parent.icon} color={parent.color} size={20} />
        </span>
        <div className="cl-cm-panel-head-text min-w-0">
          <h2 id="cl-cm-subs-title" className="cl-cm-panel-name m-0 text-[1rem] text-text wrap-anywhere [font-weight:600]">{parent.name}</h2>
          <div className="cl-cm-panel-sub text-[0.78rem] text-text-2">{parent.children.length === 0 ? t('subs.none') : t('subs.count', { count: parent.children.length })}</div>
        </div>
      </div>
      <button type="button" className={ADD} data-hint="categories-add-sub" disabled={!addAllowed} aria-describedby={addAllowed ? undefined : 'cl-cm-add-sub-note'} onClick={() => onAdd(parent.id)}>
        <Plus size={18} aria-hidden />
        {t('subs.add')}
      </button>
      {!addAllowed && <p id="cl-cm-add-sub-note" className="cl-cm-note m-0 text-[0.8rem] text-text-2">{t('subs.addLocked', { name: parent.name })}</p>}
      <ul className={LIST}>
        {parent.children.map((child) => (
          <li key={child.id} className={ROW_STATIC}>
            <div className={ROW_MAIN_STATIC}>
              <span className={CM_TILE_SM} style={{ background: child.color + '22' }}>
                <CategoryIcon icon={child.icon} color={child.color} size={15} />
              </span>
              <span className={NAME}>{child.name}</span>
            </div>
            {isLocked(child) ? <LockedChip name={child.name} /> : <RowActions cat={child} onEdit={onEdit} onDelete={onDelete} />}
          </li>
        ))}
      </ul>
    </section>
  )
}
