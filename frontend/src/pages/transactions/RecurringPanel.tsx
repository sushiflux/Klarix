import { useState, type MouseEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { CalendarDays, ChevronDown, ChevronLeft, ChevronRight, List, Pin, Trash2 } from 'lucide-react'
import Segmented from '../../components/controls/Segmented'
import Toggle from '../../components/controls/Toggle'
import Tip from '../../components/Layout/Tip'
import RecurringCalendar from './RecurringCalendar'
import { TX_ACT, TX_ACT_DANGER, TX_ACT_ON, TX_AMOUNT_EXPENSE, TX_AMOUNT_INCOME, TX_LOADING } from './classes'

// Header groups and the summary of the recurring card
const CAL_NAV = 'cl-cal-nav flex items-center gap-2'
const SUMMARY_SEP = 'cl-cal-summary-sep text-text-4'
const SUM_INCOME = 'cl-sum income text-income'
const SUM_EXPENSE = 'cl-sum expense text-expense'
import { dotColor, getDayItems, money, monthName, signed, type RT } from './shared'
import { STORAGE_KEYS } from '../../storage/keys'

const PIN_KEY = STORAGE_KEYS.calPinned

function readPinned(): boolean {
  try { return localStorage.getItem(PIN_KEY) === 'true' } catch { return false }
}

interface Props {
  recurring: RT[]
  loading: boolean
  view: 'calendar' | 'list'
  onViewChange: (view: 'calendar' | 'list') => void
  year: number
  month: number
  onMonthStep: (delta: -1 | 1) => void
  onDelete: (rt: RT) => void
  onToggleActive: (rt: RT) => void
  busyId: number | null
}

/** Card with the recurring transactions: month navigation, month totals, and the calendar or list view. */
export default function RecurringPanel({ recurring, loading, view, onViewChange, year, month, onMonthStep, onDelete, onToggleActive, busyId }: Props) {
  const { t } = useTranslation('transactions')
  const [pinned, setPinned] = useState(readPinned)
  const [expanded, setExpanded] = useState(readPinned)
  const open = expanded || pinned

  const togglePin = () => {
    const next = !pinned
    setPinned(next)
    setExpanded(next)
    try { localStorage.setItem(PIN_KEY, String(next)) } catch { /* storage refused: pin only lasts for this visit */ }
  }

  const daysInMonth = new Date(year, month + 1, 0).getDate()
  let income = 0
  let expense = 0
  for (let day = 1; day <= daysInMonth; day++) {
    for (const rt of getDayItems(recurring, day, daysInMonth, year, month)) {
      if (rt.type === 'Income') income += rt.amount
      else expense += rt.amount
    }
  }
  const diff = income - expense

  const pinLabel = pinned ? t('recurring.unpin') : t('recurring.pin')

  // A click on the head of the card (month, totals and the room around them) folds it as well; its own controls keep their click, and
  // selecting an amount to copy it is no click. The keyboard uses the button. A pinned calendar stays open, as before.
  const toggle = () => setExpanded((e) => !e)
  const onHeadClick = (e: MouseEvent<HTMLDivElement>) => {
    if (pinned || (e.target as Element).closest('button, a, input') || window.getSelection()?.toString()) return
    toggle()
  }

  return (
    <section className="cl-card cl-rec-card mb-6 overflow-hidden" aria-label={t('recurring.sectionLabel')} data-hint="calendar">
      <div className={pinned ? 'cl-cal-head' : 'cl-cal-head cursor-pointer'} onClick={onHeadClick}>
        <div className="cl-cal-header flex flex-wrap items-center justify-between gap-2 p-[0.5rem_1.25rem] [border-bottom:1px_solid_var(--c-border-l)] to-760:p-2">
          <div className={CAL_NAV}>
            <Tip label={t('recurring.prevMonth')}>
              <button type="button" className={TX_ACT} aria-label={t('recurring.prevMonth')} onClick={() => onMonthStep(-1)}><ChevronLeft size={16} aria-hidden /></button>
            </Tip>
            <span className="cl-cal-month-label min-w-34 text-center text-lg text-text [font-weight:600] to-760:min-w-0" aria-live="polite">{monthName(month)} {year}</span>
            <Tip label={t('recurring.nextMonth')}>
              <button type="button" className={TX_ACT} aria-label={t('recurring.nextMonth')} onClick={() => onMonthStep(1)}><ChevronRight size={16} aria-hidden /></button>
            </Tip>
          </div>
          {/* Where the row is too narrow, button and pin take a line of their own below the month */}
          <div className="cl-cal-tools ml-auto flex items-center gap-2 to-520:w-full">
            {!pinned && (
              <button type="button" className="cl-btn cl-btn-soft cl-cal-fold min-h-(--target) to-520:flex-auto" aria-expanded={open} onClick={toggle}>
                <CalendarDays size={18} aria-hidden className="cl-cal-fold-icon" />
                {/* Both labels share one grid cell, so the button keeps its width */}
                <span className="grid">
                  <span className={open ? '[grid-area:1/1] [visibility:hidden]' : '[grid-area:1/1]'}>{t('recurring.expand')}</span>
                  <span className={open ? '[grid-area:1/1]' : '[grid-area:1/1] [visibility:hidden]'}>{t('recurring.collapse')}</span>
                </span>
                <ChevronDown size={18} aria-hidden className={'cl-cal-fold-chevron [transition:transform_0.18s_ease] motion-reduce:[transition:none]' + (open ? ' [transform:rotate(180deg)]' : '')} />
              </button>
            )}
            <Tip label={pinLabel}>
              <button type="button" className={pinned ? TX_ACT_ON : TX_ACT} aria-label={pinLabel} aria-pressed={pinned} onClick={togglePin}><Pin size={15} aria-hidden /></button>
            </Tip>
          </div>
        </div>

        <div className="cl-cal-summary-bar flex items-center justify-between gap-4 p-[0.75rem_1.25rem] [background:var(--c-surface-2)] [border-bottom:1px_solid_var(--c-border-l)] to-760:pr-3 to-760:pl-3">
          <div className="cl-cal-summary-text flex flex-wrap items-center gap-[0.875rem] text-md">
            <span className={SUM_INCOME}>{t('recurring.income')} <strong>+{money(income)}</strong></span>
            <span className={SUMMARY_SEP} aria-hidden>·</span>
            <span className={SUM_EXPENSE}>{t('recurring.expense')} <strong>−{money(expense)}</strong></span>
            <span className={SUMMARY_SEP} aria-hidden>·</span>
            <span className={diff >= 0 ? SUM_INCOME : SUM_EXPENSE}>{t('recurring.difference')} <strong>{diff >= 0 ? '+' : '−'}{money(Math.abs(diff))}</strong></span>
          </div>
        </div>
      </div>

      {open && (
        <>
          <div className="cl-cal-view-bar flex items-center p-[0.75rem_1.25rem_0.5rem] [border-bottom:1px_solid_var(--c-border-l)] to-760:pr-3 to-760:pl-3">
            <Segmented
              size="sm"
              value={view}
              onChange={onViewChange}
              ariaLabel={t('recurring.viewLabel')}
              options={[
                { value: 'calendar', label: t('recurring.viewCalendar'), icon: <CalendarDays size={14} aria-hidden /> },
                { value: 'list', label: t('recurring.viewList'), icon: <List size={14} aria-hidden /> },
              ]}
            />
          </div>
          {loading ? (
            <div className={TX_LOADING}><div className="cl-spinner" /></div>
          ) : view === 'calendar' ? (
            <RecurringCalendar key={`${year}-${month}`} items={recurring} viewYear={year} viewMonth={month} onDelete={onDelete} />
          ) : (
            <table className="cl-table cl-rec-table">
              <thead>
                <tr>
                  <th>{t('recurring.cols.description')}</th>
                  <th>{t('recurring.cols.category')}</th>
                  <th>{t('recurring.cols.account')}</th>
                  <th>{t('recurring.cols.type')}</th>
                  <th className="cl-num">{t('recurring.cols.amount')}</th>
                  <th className="cl-center">{t('recurring.cols.day')}</th>
                  <th>{t('recurring.cols.active')}</th>
                  <th className="cl-num">{t('recurring.cols.actions')}</th>
                </tr>
              </thead>
              <tbody>
                {recurring.length === 0 ? (
                  <tr className="cl-tx-empty-row"><td colSpan={8}>{t('recurring.empty')}</td></tr>
                ) : recurring.map((rt) => (
                  <tr key={rt.id} className={rt.isActive ? '' : 'cl-rec-inactive'}>
                    <td data-label={t('recurring.cols.description')} className="cl-rec-name">{rt.description}</td>
                    <td data-label={t('recurring.cols.category')}>
                      {rt.categoryName ? (
                        <span className="cl-rec-cat inline-flex items-center gap-2"><span className="cl-dot" style={{ background: dotColor(rt) }} />{rt.categoryName}</span>
                      ) : '—'}
                    </td>
                    <td data-label={t('recurring.cols.account')} className={rt.accountName ? undefined : 'cl-rec-muted'}>{rt.accountName ?? '—'}</td>
                    <td data-label={t('recurring.cols.type')}>
                      <span className={`cl-badge ${rt.type === 'Income' ? 'income' : 'expense'}`}>{rt.type === 'Income' ? t('type.income') : t('type.expense')}</span>
                    </td>
                    <td data-label={t('recurring.cols.amount')} className="cl-num">
                      <span className={rt.type === 'Income' ? TX_AMOUNT_INCOME : TX_AMOUNT_EXPENSE}>{signed(rt.type, rt.amount)}</span>
                    </td>
                    <td data-label={t('recurring.cols.day')} className="cl-center">{rt.dayOfMonth != null ? `${rt.dayOfMonth}.` : '—'}</td>
                    <td data-label={t('recurring.cols.active')}>
                      <Toggle
                        checked={rt.isActive}
                        disabled={busyId === rt.id}
                        aria-label={t('recurring.toggleActive', { name: rt.description })}
                        onChange={() => onToggleActive(rt)}
                      />
                    </td>
                    <td data-label={t('recurring.cols.actions')} className="cl-num">
                      <Tip label={t('recurring.remove', { name: rt.description })} side="top">
                        <button type="button" className={TX_ACT_DANGER} aria-label={t('recurring.remove', { name: rt.description })} disabled={busyId === rt.id} onClick={() => onDelete(rt)}>
                          <Trash2 size={15} aria-hidden />
                        </button>
                      </Tip>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </>
      )}
    </section>
  )
}
