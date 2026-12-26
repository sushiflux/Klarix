import { Fragment, useEffect, useRef, useState, type CSSProperties, type KeyboardEvent as ReactKeyboardEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { CreditCard, Info, MoreHorizontal, Repeat2, X } from 'lucide-react'
import CategorySelect from '../../components/shared/CategorySelect'
import Tip from '../../components/Layout/Tip'
import { layoutRect, layoutViewport, uiScale } from '../../lib/layoutPx'
import { formatDate } from '../../i18n/format'
import TransactionDetailRow from './TransactionDetailRow'
import { TX_ACT_DANGER, TX_ACT_PRIMARY, TX_AMOUNT_EXPENSE, TX_AMOUNT_INCOME, TX_CHECK } from './classes'
import { dayKey, dayLabel, findSuggestionForTx, money, signed, type Cat, type Suggestion, type Tx } from './shared'

// Day total in the divider row (the cell itself, with its narrow-screen and "Leicht" rules, stays in transactions-table.css and transactions-page.css)
const DAY_TOTAL_INCOME = 'cl-tx-day-total income text-sm normal-case text-income [font-weight:600] [letter-spacing:normal]'
const DAY_TOTAL_EXPENSE = 'cl-tx-day-total expense text-sm normal-case text-expense [font-weight:600] [letter-spacing:normal]'
const MENU_ITEM = 'cl-context-menu-item flex cursor-pointer items-center gap-[0.6rem] rounded-sm p-[0.55rem_0.7rem] text-left text-md text-text-2 [font-family:inherit] [background:transparent] [border:none] [transition:background_0.1s_ease] hover:text-text hover:[background:var(--c-surface-2)]'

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
    const view = layoutViewport()
    setMenu({ tx, x: Math.max(8, Math.min(x, view.width - MENU_W - 8)), y: Math.max(8, Math.min(y, view.height - MENU_H - 8)) })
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
        <div className="cl-tx-loading cl-tx-loading--big p-12 text-center"><div className="cl-spinner" /></div>
      ) : (
        <table className="cl-table cl-tx-table">
          <colgroup>
            <col className="cl-tx-col-sel w-[56px]" />
            <col className="cl-tx-col-date w-30" />
            <col />
            <col className="cl-tx-col-cat w-56" />
            <col className="cl-tx-col-type w-26 to-1599:w-0" />
            <col className="cl-tx-col-amt w-32" />
            <col className="cl-tx-col-act w-70" />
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
                        <div className="cl-tx-divider flex items-center justify-between gap-2">
                          <span>{dayLabel(tx.date, t)}</span>
                          <span className={dayTotal >= 0 ? DAY_TOTAL_INCOME : DAY_TOTAL_EXPENSE}>
                            {dayTotal >= 0 ? '+' : '−'}{money(Math.abs(dayTotal))}
                          </span>
                        </div>
                      </td>
                    </tr>
                  )}
                  <tr
                    className={rowClass}
                    onContextMenu={(e) => { e.preventDefault(); openMenu(tx, e.clientX / uiScale(), e.clientY / uiScale()) }}
                    onClick={() => props.onToggleExpand(tx.id)}
                  >
                    <td className="cl-tx-c-sel" onClick={(e) => e.stopPropagation()}>
                      <label className={TX_CHECK}>
                        <input type="checkbox" checked={selected.has(tx.id)} onChange={() => props.onToggleSelect(tx.id)} aria-label={t('table.selectRow', { name: tx.description })} />
                      </label>
                    </td>
                    <td className="cl-tx-c-date">{formatDate(tx.date)}</td>
                    <td className="cl-tx-c-desc">
                      <div className="cl-tx-title flex flex-wrap items-center gap-[0.4rem] [font-weight:500]">
                        <span className="cl-tx-title-text wrap-anywhere">{tx.description}</span>
                        {tx.isPending && (
                          // A SEPA direct debit (mandate reference and creditor ID both set) is announced by the bank but not yet due:
                          // "upcoming", not "pending" (card payments already made). Same rule as BankSyncService for LastUpcomingAmount.
                          isUpcoming
                            ? <span className="cl-badge-upcoming">{t('pending.upcoming')}</span>
                            : <span className="cl-badge-pending">{t('pending.booked')}</span>
                        )}
                      </div>
                      {tx.notes && <div className="cl-tx-notes text-sm text-text-3 wrap-anywhere">{tx.notes}</div>}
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
                        <div className="cl-tx-cat flex max-w-full min-w-0 flex-wrap items-center gap-2 text-left">
                          <button type="button" className="cl-tx-cat-btn inline-flex max-w-full min-w-0 cursor-pointer flex-wrap items-center gap-2 rounded-sm p-[0.15rem] text-left [background:none] [border:none] [font:inherit]" aria-label={t('table.changeCategory', { name: tx.description })} onClick={() => props.onInlineCat(tx.id)}>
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
                              className="cl-cat-suggestion inline-flex cursor-pointer items-center gap-[0.35rem] rounded-sm p-[0.15rem_0.5rem] text-sm whitespace-nowrap text-text-3 italic [font-family:inherit] [background:transparent] [border:1px_dashed_var(--c-border)] [transition:border-color_0.15s_ease,color_0.15s_ease] hover:text-primary-text hover:[border-color:var(--c-primary)]"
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
                      <span className={tx.type === 'Income' ? TX_AMOUNT_INCOME : TX_AMOUNT_EXPENSE}>{signed(tx.type, tx.amount)}</span>
                    </td>
                    <td className="cl-tx-c-act cl-num" onClick={(e) => e.stopPropagation()} data-hint={hintCell ? 'rowActions' : undefined}>
                      <div className="cl-tx-actions inline-flex items-center justify-end gap-1.5">
                        {suggestion ? (
                          <>
                            <button
                              type="button"
                              className="cl-recurring-suggest-badge relative inline-flex min-h-[32px] cursor-pointer items-center gap-[0.3rem] rounded-badge p-[0.3rem_0.6rem] text-sm whitespace-nowrap text-primary-text [font-family:inherit] [background:var(--c-act-primary)] [border:none] [font-weight:600] [transition:background_0.15s_ease] not-disabled:hover:[background:var(--c-act-primary-h)] disabled:cursor-default disabled:[opacity:0.5]"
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
                                className={TX_ACT_DANGER}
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
                              className={TX_ACT_PRIMARY}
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
                            className={TX_ACT_PRIMARY}
                            aria-label={t('table.moreActions', { name: tx.description })}
                            aria-haspopup="menu"
                            aria-expanded={menu?.tx.id === tx.id}
                            onClick={(e) => {
                              const r = layoutRect(e.currentTarget)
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
    <div className="cl-context-menu-backdrop inset-0 z-200 [position:fixed]" onClick={() => onClose(false)} onContextMenu={(e) => { e.preventDefault(); onClose(false) }}>
      <div
        ref={ref}
        className="cl-context-menu flex min-w-[220px] flex-col gap-[2px] rounded-md p-[0.35rem] [background:var(--c-surface)] [border:1px_solid_var(--c-border)] [box-shadow:var(--s-lg)] [position:fixed] leicht:[border-color:var(--c-border)]"
        role="menu"
        aria-label={t('menu.label', { name: menu.tx.description })}
        style={{ top: menu.y, left: menu.x }}
        onClick={(e) => e.stopPropagation()}
        onKeyDown={onKeyDown}
      >
        <button type="button" role="menuitem" className={MENU_ITEM} onClick={onRecurring}>
          <Repeat2 size={14} aria-hidden />
          {t('menu.recurring')}
        </button>
        <button type="button" role="menuitem" className={MENU_ITEM} onClick={onDebt}>
          <CreditCard size={14} aria-hidden />
          {t('menu.debt')}
        </button>
        <button type="button" role="menuitem" className={MENU_ITEM} onClick={onDetails}>
          <Info size={14} aria-hidden />
          {expanded ? t('menu.hideDetails') : t('menu.details')}
        </button>
      </div>
    </div>
  )
}
