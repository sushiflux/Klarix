import { useState, useRef, useEffect, useId, type KeyboardEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { ChevronDown, Search, X, Plus } from 'lucide-react'
import { groupByParent, create as createCategory, type Category } from '../../api/categories'
import { required } from '../../lib/rules'
import { nextColor } from '../../lib/nextColor'
import { useFormValidation } from '../../hooks/useFormValidation'
import CategoryIcon from './CategoryIcon'
import Field from '../form/Field'
import LoadingButton from '../controls/LoadingButton'
import ErrorNotice from '../feedback/ErrorNotice'

interface Props {
  value: number | null
  onChange: (id: number | null) => void
  categories: Category[]
  placeholder?: string
  /** Names the field for assistive technology (the visible label belongs to the caller). */
  ariaLabel?: string
  // For inline editing (e.g. a click on the category cell of a table): starts with the dropdown open and reports through
  // onRequestClose when it should fold up (a choice was made or the user clicked outside), so the caller can switch back to the static view.
  startOpen?: boolean
  onRequestClose?: () => void
  // Called after a new category or sub-category was created inside the dropdown, so the caller reloads its category list
  // (CategorySelect keeps no copy of the list: `categories` always comes from the caller).
  onCategoryCreated?: (newCategory: Category) => void
}

export default function CategorySelect({ value, onChange, categories, placeholder, ariaLabel, startOpen = false, onRequestClose, onCategoryCreated }: Props) {
  const { t } = useTranslation('shared')
  const { t: tDialogs } = useTranslation('dialogs')
  const none = placeholder ?? t('category.none')
  const listId = useId()
  const [open, setOpen] = useState(startOpen)
  const [search, setSearch] = useState('')
  const containerRef = useRef<HTMLDivElement>(null)

  // Inline "create category" form at the foot of the dropdown: saves the detour to the category page when the fitting
  // (sub-)category is missing while assigning a transaction.
  const [creating, setCreating] = useState(false)
  const [newName, setNewName] = useState('')
  const [newParent, setNewParent] = useState<number | null>(null)
  const [newColor, setNewColor] = useState('')
  // Colours of the categories created here: they count before the caller's list has caught up
  const createdColors = useRef<string[]>([])
  const [saving, setSaving] = useState(false)
  const [createError, setCreateError] = useState<unknown>(null)
  const form = useFormValidation({ name: [required()] }, { name: newName })

  const selected = categories.find((c) => c.id === value)
  const term = search.toLowerCase()
  // Grouped by parent, filtered inside each group: a parent stays visible when it matches itself OR one of its sub-categories
  // matches (typing "steam" still shows under which parent ("Games") it lives).
  const groups = groupByParent(categories)
    .map((g) => ({
      ...g,
      matchesSelf: g.name.toLowerCase().includes(term),
      children: g.children.filter((c) => c.name.toLowerCase().includes(term)),
    }))
    .filter((g) => g.matchesSelf || g.children.length > 0)

  // Only main categories qualify as the parent of a new one (mirrors CategoryService.ValidateParentAsync).
  const parentOptions = groupByParent(categories)

  useEffect(() => {
    const handleClick = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false)
        onRequestClose?.()
      }
    }
    document.addEventListener('mousedown', handleClick)
    return () => document.removeEventListener('mousedown', handleClick)
  }, [onRequestClose])

  const resetCreateForm = () => {
    setCreating(false); setNewName(''); setNewParent(null); setCreateError(null); form.reset()
  }

  const closeDropdown = () => {
    setOpen(false); onRequestClose?.(); resetCreateForm()
  }

  const choose = (id: number | null) => { onChange(id); closeDropdown() }

  // The start colour is drawn once, when the form opens
  const startCreating = () => {
    setNewColor(nextColor([...categories.map((c) => c.color), ...createdColors.current]))
    setNewName(search)
    setCreating(true)
  }

  const submitCreate = async () => {
    if (saving || !form.attempt()) return
    setSaving(true); setCreateError(null)
    try {
      const created = await createCategory({
        name: newName.trim(), color: newColor, icon: 'receipt', isDefault: false, parentCategoryId: newParent,
      })
      createdColors.current.push(created.color)
      onCategoryCreated?.(created)
      onChange(created.id)
      closeDropdown()
    } catch (err) {
      setCreateError(err)
    } finally {
      setSaving(false)
    }
  }

  // Esc folds the dropdown up and stops there: a surrounding dialog must not close with it
  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.key === 'Escape' && open) {
      e.stopPropagation()
      closeDropdown()
    }
  }

  return (
    <div ref={containerRef} className="cl-catsel" onKeyDown={onKeyDown}>
      <button
        type="button"
        className="cl-input cl-catsel-trigger"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={open ? listId : undefined}
        aria-label={ariaLabel}
        onClick={() => { setOpen(!open); setSearch('') }}
      >
        {selected ? (
          <span className="cl-catsel-value">
            <span className="cl-dot" style={{ background: selected.color }} />
            <CategoryIcon icon={selected.icon} color={selected.color} size={18} />
            <span className="cl-catsel-name">{selected.name}</span>
          </span>
        ) : (
          <span className="cl-catsel-placeholder">{none}</span>
        )}
        <ChevronDown size={16} aria-hidden />
      </button>

      {open && (
        <div className="cl-catsel-pop" style={creating ? { maxHeight: 'none' } : undefined}>
          <div className="cl-catsel-search">
            <Search size={15} aria-hidden />
            <input type="text" placeholder={t('category.search')} aria-label={t('category.search')} value={search}
              onChange={(e) => setSearch(e.target.value)} autoFocus />
            {search && (
              <button type="button" className="cl-catsel-clear" aria-label={t('category.clearSearch')} onClick={() => setSearch('')}>
                <X size={14} aria-hidden />
              </button>
            )}
          </div>

          {!creating && (
            <div id={listId} role="listbox" aria-label={ariaLabel ?? t('category.label')} className="cl-catsel-list cl-scroll">
              <button type="button" role="option" aria-selected={value === null} className="cl-catsel-opt cl-catsel-opt--none" onClick={() => choose(null)}>
                {none}
              </button>
              {groups.map((g) => (
                <div key={g.id}>
                  <button type="button" role="option" aria-selected={value === g.id} className="cl-catsel-opt" data-selected={value === g.id || undefined} onClick={() => choose(g.id)}>
                    <span className="cl-dot" style={{ background: g.color }} />
                    <CategoryIcon icon={g.icon} color={g.color} size={18} />
                    <span>{g.name}</span>
                  </button>
                  {g.children.map((c) => (
                    <button key={c.id} type="button" role="option" aria-selected={value === c.id} className="cl-catsel-opt cl-catsel-opt--child" data-selected={value === c.id || undefined} onClick={() => choose(c.id)}>
                      <span className="cl-dot cl-dot--sm" style={{ background: c.color }} />
                      <CategoryIcon icon={c.icon} color={c.color} size={16} />
                      <span>{c.name}</span>
                    </button>
                  ))}
                </div>
              ))}
              {groups.length === 0 && <div className="cl-catsel-empty">{t('category.empty')}</div>}
            </div>
          )}

          {!creating ? (
            <button type="button" className="cl-catsel-add" onClick={startCreating}>
              <Plus size={15} aria-hidden /> {t('category.create')}
            </button>
          ) : (
            <div className="cl-catsel-create" onClick={(e) => e.stopPropagation()}>
              <Field {...form.field('name')} label={t('category.newName')} value={newName} onChange={(v) => { setNewName(v); setCreateError(null) }}
                autoComplete="off" autoFocus />
              <div className="cl-field">
                <label htmlFor={`${listId}-parent`}>{t('category.parent')}</label>
                <select id={`${listId}-parent`} className="cl-input" value={newParent ?? ''}
                  onChange={(e) => setNewParent(e.target.value ? parseInt(e.target.value, 10) : null)}>
                  <option value="">{t('category.noParent')}</option>
                  {parentOptions.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
                </select>
              </div>
              <div className="cl-catsel-color">
                <input id={`${listId}-color`} type="color" value={newColor} onChange={(e) => setNewColor(e.target.value)} />
                <label htmlFor={`${listId}-color`}>{t('category.color')}</label>
              </div>
              {createError != null && <ErrorNotice error={createError} title={t('category.createFailed')} />}
              <div className="cl-catsel-create-actions">
                <button type="button" className="cl-btn cl-btn-ghost" onClick={resetCreateForm}>{tDialogs('cancel')}</button>
                <LoadingButton type="button" className="cl-btn cl-add-accent" loading={saving} onClick={submitCreate}>
                  {t('category.createSubmit')}
                </LoadingButton>
              </div>
            </div>
          )}
        </div>
      )}
    </div>
  )
}
