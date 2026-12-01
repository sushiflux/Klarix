import { Fragment, useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ChevronDown } from 'lucide-react'
import Segmented from '../../components/controls/Segmented'
import * as catApi from '../../api/categories'
import { monthName, type Cat } from './shared'

// Filter trigger: looks like an input (.cl-input), opens a checkbox popover below it. Its min-height stays in filter-bar.css: the
// "Leicht" height of .cl-input wins over it there.
const TRIGGER = 'cl-input cl-filter-trigger flex w-full cursor-pointer items-center justify-between gap-[0.4rem] text-left text-text-2'
const TRIGGER_ACTIVE = 'cl-input cl-filter-trigger cl-filter-trigger--active flex w-full cursor-pointer items-center justify-between gap-[0.4rem] text-left text-text [border-color:var(--c-primary)] [box-shadow:0_0_0_1px_var(--c-primary)]'
const POPOVER_GRID = 'cl-filter-popover cl-filter-popover--grid grid grid-cols-[1fr_1fr_1fr] absolute top-[calc(100%+6px)] left-0 z-20 min-w-[200px] max-w-[min(260px,calc(100vw-3rem))] flex-col gap-[0.1rem] rounded-md p-2 [background:var(--c-surface)] [border:1px_solid_var(--c-border)] [box-shadow:var(--s-lg)] leicht:[border-color:var(--c-border)]'
const POPOVER_SCROLL = 'cl-filter-popover cl-filter-popover--scroll flex max-h-[280px] overflow-y-auto absolute top-[calc(100%+6px)] left-0 z-20 min-w-[200px] max-w-[min(260px,calc(100vw-3rem))] flex-col gap-[0.1rem] rounded-md p-2 [background:var(--c-surface)] [border:1px_solid_var(--c-border)] [box-shadow:var(--s-lg)] leicht:[border-color:var(--c-border)]'
const CHECK_ROW = 'cl-filter-check-row flex min-h-(--target) cursor-pointer items-center gap-2 rounded-sm whitespace-normal text-text-2 wrap-anywhere hover:text-text hover:[background:var(--c-surface-2)] p-[0.3rem_0.5rem] text-[0.82rem]'
const CHECK_ROW_CHILD = 'cl-filter-check-row cl-filter-check-row--child flex min-h-(--target) cursor-pointer items-center gap-2 rounded-sm whitespace-normal text-text-2 wrap-anywhere hover:text-text hover:[background:var(--c-surface-2)] p-[0.3rem_0.5rem_0.3rem_1.5rem] text-[0.78rem]'
// The three parts of the bar take the full width each on narrow screens
const POPOVER_WRAP = 'cl-filter-popover-wrap relative max-w-[200px] min-w-[130px] flex-[1_1_150px] to-760:max-w-none to-760:flex-[1_1_100%]'

export type TypeFilter = '' | 'Income' | 'Expense'
type Kind = 'month' | 'cat'

interface Props {
  search: string
  onSearch: (value: string) => void
  type: TypeFilter
  onType: (value: TypeFilter) => void
  months: string[]
  cats: string[]
  onToggle: (kind: Kind, value: string) => void
  categories: Cat[]
  canReset: boolean
  onReset: () => void
}

/**
 * Search, type choice (Segmented) and two multi-select filters (months, categories) that open a checkbox list. The account has its own
 * bar above (shared with Dashboard and Budget). Every value is held by the page in the URL, so a reload keeps the filtered view.
 */
export default function FilterBar({ search, onSearch, type, onType, months, cats, onToggle, categories, canReset, onReset }: Props) {
  const { t } = useTranslation('transactions')
  const [open, setOpen] = useState<Kind | null>(null)
  const barRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (open === null) return
    const onDown = (e: MouseEvent) => {
      if (barRef.current && !barRef.current.contains(e.target as Node)) setOpen(null)
    }
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(null)
    }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('mousedown', onDown)
      document.removeEventListener('keydown', onKey)
    }
  }, [open])

  const monthLabel = months.length === 0 ? t('filter.allMonths') : months.length === 1 ? monthName(Number(months[0]), 'short') : t('filter.months', { count: months.length })
  const catLabel = cats.length === 0 ? t('filter.allCategories')
    : cats.length === 1 ? (categories.find((c) => String(c.id) === cats[0])?.name ?? t('filter.categories', { count: 1 }))
    : t('filter.categories', { count: cats.length })

  const trigger = (kind: Kind, label: string, active: boolean, aria: string) => (
    <button
      type="button"
      className={active ? TRIGGER_ACTIVE : TRIGGER}
      aria-haspopup="true"
      aria-expanded={open === kind}
      aria-label={`${aria}: ${label}`}
      onClick={() => setOpen((p) => (p === kind ? null : kind))}
    >
      <span className="cl-filter-trigger-text min-w-0 flex-auto wrap-anywhere">{label}</span>
      <ChevronDown size={14} aria-hidden />
    </button>
  )

  return (
    <div className="cl-card cl-card-pad cl-filter-bar mb-5 flex flex-wrap items-center gap-3" ref={barRef} role="search" aria-label={t('filter.label')} data-hint="filters">
      <div className="cl-filter-field min-w-[180px] flex-[2_1_180px] to-760:max-w-none to-760:flex-[1_1_100%]">
        <input
          className="cl-input"
          type="search"
          placeholder={t('filter.search')}
          aria-label={t('filter.searchLabel')}
          value={search}
          onChange={(e) => onSearch(e.target.value)}
        />
      </div>

      <Segmented
        value={type}
        onChange={onType}
        ariaLabel={t('filter.typeLabel')}
        options={[
          { value: '', label: t('filter.typeAll') },
          { value: 'Income', label: t('filter.typeIncome') },
          { value: 'Expense', label: t('filter.typeExpense') },
        ]}
      />

      <div className={POPOVER_WRAP}>
        {trigger('month', monthLabel, months.length > 0, t('filter.monthLabel'))}
        {open === 'month' && (
          <div className={POPOVER_GRID} role="group" aria-label={t('filter.monthLabel')}>
            {Array.from({ length: 12 }, (_, i) => (
              <label key={i} className={CHECK_ROW}>
                <input type="checkbox" checked={months.includes(String(i))} onChange={() => onToggle('month', String(i))} />
                {monthName(i, 'short')}
              </label>
            ))}
          </div>
        )}
      </div>

      <div className={POPOVER_WRAP}>
        {trigger('cat', catLabel, cats.length > 0, t('filter.categoryLabel'))}
        {open === 'cat' && (
          <div className={POPOVER_SCROLL} role="group" aria-label={t('filter.categoryLabel')}>
            {catApi.groupByParent(categories).map((p) => (
              <Fragment key={p.id}>
                <label className={CHECK_ROW}>
                  <input type="checkbox" checked={cats.includes(String(p.id))} onChange={() => onToggle('cat', String(p.id))} />
                  {p.name}
                </label>
                {p.children.map((c) => (
                  <label key={c.id} className={CHECK_ROW_CHILD}>
                    <input type="checkbox" checked={cats.includes(String(c.id))} onChange={() => onToggle('cat', String(c.id))} />
                    {c.name}
                  </label>
                ))}
              </Fragment>
            ))}
          </div>
        )}
      </div>

      <div className="cl-filter-reset flex-none to-760:max-w-none to-760:flex-[1_1_100%]">
        <button type="button" className="cl-btn cl-btn-ghost" disabled={!canReset} onClick={onReset}>{t('filter.reset')}</button>
      </div>
    </div>
  )
}
