import { Fragment, useEffect, useRef, useState, type CSSProperties, type KeyboardEvent as ReactKeyboardEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { CreditCard, Info, MoreHorizontal, Repeat2, X } from 'lucide-react'
import CategorySelect from '../../components/shared/CategorySelect'
import Tip from '../../components/Layout/Tip'
import { formatDate } from '../../i18n/format'
import TransactionDetailRow from './TransactionDetailRow'
import { dayKey, dayLabel, findSuggestionForTx, money, signed, type Cat, type Suggestion, type Tx } from './shared'

interface Props {
  rows: Tx[]
  loading: boolean
  categories: Cat[]
  suggestions: Suggestion[]
  selected: Set<number>
  onToggleSelect: (id: number) => void
  expandedId: number | null
  onToggleExpand: (id: number) => void
  inlineCatId: number | null
  onInlineCat: (id: number | null) => void
  onCategoryChange: (tx: Tx, categoryId: number | null) => void
  onCategoryCreated: (cat: Cat) => void
  onMarkRecurring: (tx: Tx) => void
  onOpenSuggestion: (s: Suggestion) => void
  onDismissSuggestion: (s: Suggestion) => void
  onAddAsDebt: (tx: Tx) => void
  suggestionWorking: string | null
  recurringBusyId: number | null
}

interface MenuState { tx: Tx; x: number; y: number }

const MENU_W = 248
const MENU_H = 150

/** The transaction list: day groups with net totals, selection, inline category change, row actions and the per-row action menu. */
export default function TransactionsTable(props: Props) {
  const { rows, loading, categories, suggestions, selected, expandedId, inlineCatId, suggestionWorking, recurringBusyId } = props
  const { t } = useTranslation('transactions')
  const [menu, setMenu] = useState<MenuState | null>(null)
  const openerRef = useRef<HTMLElement | null>(null)

  const openMenu = (tx: Tx, x: number, y: number) => {
    openerRef.current = document.activeElement as HTMLElement | null
    setMenu({ tx, x: Math.max(8, Math.min(x, window.innerWidth - MENU_W - 8)), y: Math.max(8, Math.min(y, window.innerHeight - MENU_H - 8)) })
  }
  const closeMenu = (restoreFocus = true) => {
    setMenu(null)
    if (restoreFocus) openerRef.current?.focus?.()
  }

  // Net total per day for the divider rows (the backend already sorts by date, newest first).
  const dayTotals = new Map<string, number>()
  for (const r of rows) {
    const key = dayKey(r.date)
    dayTotals.set(key, (dayTotals.get(key) ?? 0) + (r.type === 'Income' ? r.amount : -r.amount))
  }

  return (
    <div className="cl-card" data-hint="list">
      {loading ? (
        <div className="cl-tx-loading cl-tx-loading--big"><div className="cl-spinner" /></div>
      ) : (
        <table className="cl-table cl-tx-table">
          <colgroup>
            <col className="cl-tx-col-sel" />
            <col className="cl-tx-col-date" />
            <col />
            <col className="cl-tx-col-cat" />
            <col className="cl-tx-col-type" />
            <col className="cl-tx-col-amt" />
            <col className="cl-tx-col-act" />
          </colgroup>
          <thead>
            <tr>
              <th className="cl-tx-c-sel" />
              <th className="cl-tx-c-date">{t('table.date')}</th>
              <th className="cl-tx-c-desc">{t('table.description')}</th>
              <th className="cl-tx-c-cat">{t('table.category')}</th>
              <th className="cl-tx-c-type">{t('table.type')}</th>
              <th className="cl-tx-c-amt cl-num">{t('table.amount')}</th>
              <th className="cl-tx-c-act"><span className="cl-sr-only">{t('table.actions')}</span></th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 ? (
              <tr className="cl-tx-empty-row"><td colSpan={7}>{t('table.empty')}</td></tr>
            ) : rows.map((tx, index) => {
              const key = dayKey(tx.date)
              const isNewDay = index === 0 || key !== dayKey(rows[index - 1].date)
              const dayTotal = dayTotals.get(key) ?? 0
              const suggestion = findSuggestionForTx(tx, suggestions)
              const hintCell = index === 0
              const isUpcoming = tx.isPending && tx.mandateReference && tx.creditorId
              const rowClass = [selected.has(tx.id) ? 'cl-row-selected' : '', tx.isPending ? 'cl-row-pending' : '', 'cl-row-clickable'].join(' ').trim()

              return (
                <Fragment key={tx.id}>
                  {isNewDay && (
                    <tr className="cl-tx-day-divider">
                      <td colSpan={7}>
                        <div className="cl-tx-divider">
                          <span>{dayLabel(tx.date, t)}</span>
                          <span className={`cl-tx-day-total ${dayTotal >= 0 ? 'income' : 'expense'}`}>
                            {dayTotal >= 0 ? '+' : '−'}{money(Math.abs(dayTotal))}
                          </span>
                        </div>
                      </td>
                    </tr>
                  )}
                  <tr
                    className={rowClass}
                    onContextMenu={(e) => { e.preventDefault(); openMenu(tx, e.clientX, e.clientY) }}
                    onClick={() => props.onToggleExpand(tx.id)}
                  >
                    <td className="cl-tx-c-sel" onClick={(e) => e.stopPropagation()}>
                      <label className="cl-tx-check">
                        <input type="checkbox" checked={selected.has(tx.id)} onChange={() => props.onToggleSelect(tx.id)} aria-label={t('table.selectRow', { name: tx.description })} />
                      </label>
                    </td>
                    <td className="cl-tx-c-date">{formatDate(tx.date)}</td>
                    <td className="cl-tx-c-desc">
                      <div className="cl-tx-title">
                        <span className="cl-tx-title-text">{tx.description}</span>
                        {tx.isPending && (
                          // A SEPA direct debit (mandate reference and creditor ID both set) is announced by the bank but not yet due:
                          // "upcoming", not "pending" (card payments already made). Same rule as BankSyncService for LastUpcomingAmount.
                          isUpcoming
                            ? <span className="cl-badge-upcoming">{t('pending.upcoming')}</span>
                            : <span className="cl-badge-pending">{t('pending.booked')}</span>
                        )}
                      </div>
                      {tx.notes && <div className="cl-tx-notes">{tx.notes}</div>}
                    </td>
                    <td className="cl-tx-c-cat" onClick={(e) => e.stopPropagation()}>
                      {inlineCatId === tx.id ? (
                        <CategorySelect
                          value={tx.categoryId}
                          categories={categories}
                          startOpen
                          onRequestClose={() => props.onInlineCat(null)}
                          onChange={(id) => props.onCategoryChange(tx, id)}
                          onCategoryCreated={props.onCategoryCreated}
                        />
                      ) : (
                        <div className="cl-tx-cat">
                          <button type="button" className="cl-tx-cat-btn" aria-label={t('table.changeCategory', { name: tx.description })} onClick={() => props.onInlineCat(tx.id)}>
                            {tx.category?.parentCategory ? (
                              <>
                                <span className="cl-cat-badge" style={{ '--cat-color': tx.category.parentCategory.color } as CSSProperties}>{tx.category.parentCategory.name}</span>
                                <span className="cl-cat-badge-sep" aria-hidden>|</span>
                                <span className="cl-cat-badge" style={{ '--cat-color': tx.category.color } as CSSProperties}>{tx.category.name}</span>
                              </>
                            ) : (
                              <span className="cl-cat-badge" style={{ '--cat-color': tx.category?.color ?? 'var(--c-text-3)' } as CSSProperties}>{tx.category?.name ?? '—'}</span>
                            )}
                          </button>
                          {tx.suggestedCategoryId != null && (
                            <button
                              type="button"
                              className="cl-cat-suggestion"
                              aria-label={t('table.acceptSuggestion', { category: tx.suggestedCategoryName ?? '', name: tx.description })}
                              onClick={() => props.onCategoryChange(tx, tx.suggestedCategoryId!)}
                            >
                              <span className="cl-dot" style={{ background: tx.suggestedCategoryColor ?? 'var(--c-text-4)' }} aria-hidden />
                              {tx.suggestedCategoryName}?
                            </button>
                          )}
                        </div>
                      )}
                    </td>
                    <td className="cl-tx-c-type"><span className={`cl-badge ${tx.type === 'Income' ? 'income' : 'expense'}`}>{tx.type === 'Income' ? t('type.income') : t('type.expense')}</span></td>
                    <td className="cl-tx-c-amt cl-num">
                      <span className={`cl-tx-amount ${tx.type === 'Income' ? 'income' : 'expense'}`}>{signed(tx.type, tx.amount)}</span>
                    </td>
                    <td className="cl-tx-c-act cl-num" onClick={(e) => e.stopPropagation()} data-hint={hintCell ? 'rowActions' : undefined}>
                      <div className="cl-tx-actions">
                        {suggestion ? (
                          <>
                            <button
                              type="button"
                              className="cl-recurring-suggest-badge"
                              aria-label={t('table.recurringSuggestLabel', { name: tx.description, count: suggestion.occurrences })}
                              onClick={() => props.onOpenSuggestion(suggestion)}
                              disabled={suggestionWorking === suggestion.pattern}
                            >
                              <Repeat2 size={13} aria-hidden />
                              {t('table.recurringSuggest')}
                            </button>
                            <Tip label={t('table.dismissSuggestion', { name: tx.description })} side="top">
                              <button
                                type="button"
                                className="cl-tx-act"
                                aria-label={t('table.dismissSuggestion', { name: tx.description })}
                                onClick={() => props.onDismissSuggestion(suggestion)}
                                disabled={suggestionWorking === suggestion.pattern}
                              >
                                <X size={14} aria-hidden />
                              </button>
                            </Tip>
                          </>
                        ) : (
                          <Tip label={t('table.markRecurring', { name: tx.description })} side="top">
                            <button
                              type="button"
                              className="cl-tx-act"
                              aria-label={t('table.markRecurring', { name: tx.description })}
                              onClick={() => { if (recurringBusyId !== tx.id) props.onMarkRecurring(tx) }}
                              disabled={recurringBusyId === tx.id}
                            >
                              <Repeat2 size={15} aria-hidden />
                            </button>
                          </Tip>
                        )}
                        <Tip label={t('table.moreActions', { name: tx.description })} side="top">
                          <button
                            type="button"
                            className="cl-tx-act"
                            aria-label={t('table.moreActions', { name: tx.description })}
                            aria-haspopup="menu"
                            aria-expanded={menu?.tx.id === tx.id}
                            onClick={(e) => {
                              const r = e.currentTarget.getBoundingClientRect()
                              openMenu(tx, r.right - MENU_W, r.bottom + 4)
                            }}
                          >
                            <MoreHorizontal size={16} aria-hidden />
                          </button>
                        </Tip>
                      </div>
                    </td>
                  </tr>
                  {expandedId === tx.id && <TransactionDetailRow tx={tx} leadingCols={2} trailingCols={5} />}
                </Fragment>
              )
            })}
          </tbody>
        </table>
      )}

      {menu && (
        <ActionMenu
          menu={menu}
          expanded={expandedId === menu.tx.id}
          onClose={closeMenu}
          onRecurring={() => { closeMenu(false); props.onMarkRecurring(menu.tx) }}
          onDebt={() => { closeMenu(false); props.onAddAsDebt(menu.tx) }}
          onDetails={() => { closeMenu(false); props.onToggleExpand(menu.tx.id) }}
        />
      )}
    </div>
  )
}

function ActionMenu({ menu, expanded, onClose, onRecurring, onDebt, onDetails }: {
  menu: MenuState
  expanded: boolean
  onClose: (restoreFocus?: boolean) => void
  onRecurring: () => void
  onDebt: () => void
  onDetails: () => void
}) {
  const { t } = useTranslation('transactions')
  const ref = useRef<HTMLDivElement>(null)

  useEffect(() => {
    ref.current?.querySelector<HTMLButtonElement>('[role="menuitem"]')?.focus()
  }, [])

  const onKeyDown = (e: ReactKeyboardEvent<HTMLDivElement>) => {
    const items = Array.from(ref.current?.querySelectorAll<HTMLButtonElement>('[role="menuitem"]') ?? [])
    const index = items.indexOf(document.activeElement as HTMLButtonElement)
    if (e.key === 'Escape') { e.preventDefault(); onClose() }
    else if (e.key === 'ArrowDown') { e.preventDefault(); items[(index + 1) % items.length]?.focus() }
    else if (e.key === 'ArrowUp') { e.preventDefault(); items[(index - 1 + items.length) % items.length]?.focus() }
    else if (e.key === 'Home') { e.preventDefault(); items[0]?.focus() }
    else if (e.key === 'End') { e.preventDefault(); items[items.length - 1]?.focus() }
    else if (e.key === 'Tab') onClose(false)
  }

  return (
    <div className="cl-context-menu-backdrop" onClick={() => onClose(false)} onContextMenu={(e) => { e.preventDefault(); onClose(false) }}>
      <div
        ref={ref}
        className="cl-context-menu"
        role="menu"
        aria-label={t('menu.label', { name: menu.tx.description })}
        style={{ top: menu.y, left: menu.x }}
        onClick={(e) => e.stopPropagation()}
        onKeyDown={onKeyDown}
      >
        <button type="button" role="menuitem" className="cl-context-menu-item" onClick={onRecurring}>
          <Repeat2 size={14} aria-hidden />
          {t('menu.recurring')}
        </button>
        <button type="button" role="menuitem" className="cl-context-menu-item" onClick={onDebt}>
          <CreditCard size={14} aria-hidden />
          {t('menu.debt')}
        </button>
        <button type="button" role="menuitem" className="cl-context-menu-item" onClick={onDetails}>
          <Info size={14} aria-hidden />
          {expanded ? t('menu.hideDetails') : t('menu.details')}
        </button>
      </div>
    </div>
  )
}
