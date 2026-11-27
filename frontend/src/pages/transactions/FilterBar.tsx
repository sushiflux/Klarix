import { Fragment, useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ChevronDown } from 'lucide-react'
import Segmented from '../../components/controls/Segmented'
import * as catApi from '../../api/categories'
import { monthName, type Acc, type Cat } from './shared'

export type TypeFilter = '' | 'Income' | 'Expense'
type Kind = 'month' | 'acc' | 'cat'

interface Props {
  search: string
  onSearch: (value: string) => void
  type: TypeFilter
  onType: (value: TypeFilter) => void
  months: string[]
  accs: string[]
  cats: string[]
  onToggle: (kind: Kind, value: string) => void
  accounts: Acc[]
  categories: Cat[]
  canReset: boolean
  onReset: () => void
}

/**
 * Search, type choice (Segmented) and three multi-select filters (months, accounts, categories) that open a checkbox list.
 * Every value is held by the page in the URL, so a reload keeps the filtered view.
 */
export default function FilterBar({ search, onSearch, type, onType, months, accs, cats, onToggle, accounts, categories, canReset, onReset }: Props) {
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
  const accLabel = accs.length === 0 ? t('filter.allAccounts')
    : accs.length === 1 ? (accounts.find(({ account }) => String(account.id) === accs[0])?.account.name ?? t('filter.accounts', { count: 1 }))
    : t('filter.accounts', { count: accs.length })
  const catLabel = cats.length === 0 ? t('filter.allCategories')
    : cats.length === 1 ? (categories.find((c) => String(c.id) === cats[0])?.name ?? t('filter.categories', { count: 1 }))
    : t('filter.categories', { count: cats.length })

  const trigger = (kind: Kind, label: string, active: boolean, aria: string) => (
    <button
      type="button"
      className={`cl-input cl-filter-trigger${active ? ' cl-filter-trigger--active' : ''}`}
      aria-haspopup="true"
      aria-expanded={open === kind}
      aria-label={`${aria}: ${label}`}
      onClick={() => setOpen((p) => (p === kind ? null : kind))}
    >
      <span className="cl-filter-trigger-text">{label}</span>
      <ChevronDown size={14} aria-hidden />
    </button>
  )

  return (
    <div className="cl-card cl-card-pad cl-filter-bar" ref={barRef} role="search" aria-label={t('filter.label')} data-hint="filters">
      <div className="cl-filter-field">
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

      <div className="cl-filter-popover-wrap">
        {trigger('month', monthLabel, months.length > 0, t('filter.monthLabel'))}
        {open === 'month' && (
          <div className="cl-filter-popover cl-filter-popover--grid" role="group" aria-label={t('filter.monthLabel')}>
            {Array.from({ length: 12 }, (_, i) => (
              <label key={i} className="cl-filter-check-row">
                <input type="checkbox" checked={months.includes(String(i))} onChange={() => onToggle('month', String(i))} />
                {monthName(i, 'short')}
              </label>
            ))}
          </div>
        )}
      </div>

      <div className="cl-filter-popover-wrap">
        {trigger('acc', accLabel, accs.length > 0, t('filter.accountLabel'))}
        {open === 'acc' && (
          <div className="cl-filter-popover" role="group" aria-label={t('filter.accountLabel')}>
            {accounts.map(({ account: a }) => (
              <label key={a.id} className="cl-filter-check-row">
                <input type="checkbox" checked={accs.includes(String(a.id))} onChange={() => onToggle('acc', String(a.id))} />
                {a.name}
              </label>
            ))}
          </div>
        )}
      </div>

      <div className="cl-filter-popover-wrap">
        {trigger('cat', catLabel, cats.length > 0, t('filter.categoryLabel'))}
        {open === 'cat' && (
          <div className="cl-filter-popover cl-filter-popover--scroll" role="group" aria-label={t('filter.categoryLabel')}>
            {catApi.groupByParent(categories).map((p) => (
              <Fragment key={p.id}>
                <label className="cl-filter-check-row">
                  <input type="checkbox" checked={cats.includes(String(p.id))} onChange={() => onToggle('cat', String(p.id))} />
                  {p.name}
                </label>
                {p.children.map((c) => (
                  <label key={c.id} className="cl-filter-check-row cl-filter-check-row--child">
                    <input type="checkbox" checked={cats.includes(String(c.id))} onChange={() => onToggle('cat', String(c.id))} />
                    {c.name}
                  </label>
                ))}
              </Fragment>
            ))}
          </div>
        )}
      </div>

      <div className="cl-filter-reset">
        <button type="button" className="cl-btn cl-btn-ghost" disabled={!canReset} onClick={onReset}>{t('filter.reset')}</button>
      </div>
    </div>
  )
}
