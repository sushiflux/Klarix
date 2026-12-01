import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Trash2 } from 'lucide-react'
import Tip from '../../components/Layout/Tip'
import { dotColor, getDayItems, money, monthName, signed, weekdayShort, type RT } from './shared'
import { TX_ACT_DANGER } from './classes'

// Day cells: base, today and "has entries" (only those look clickable) as full strings. The z-index of a hovered cell and of the
// cell with the open popover, and the popover's position, stay in pages/transactions/transactions-page.css (see there).
const CELL = 'cl-cal-cell relative flex min-h-20 flex-col gap-[0.15rem] overflow-visible rounded-sm p-[0.45rem_0.5rem] [transition:border-color_0.15s,background_0.15s] to-760:min-h-14 to-760:p-[0.3rem] [background:var(--c-surface-2)] [border:1px_solid_var(--c-border-l)]'
const CELL_HAS = 'cl-cal-cell cl-cal-cell--has relative flex min-h-20 flex-col gap-[0.15rem] overflow-visible rounded-sm p-[0.45rem_0.5rem] [transition:border-color_0.15s,background_0.15s] to-760:min-h-14 to-760:p-[0.3rem] [background:var(--c-surface-2)] [border:1px_solid_var(--c-border-l)] hover:[background:var(--c-surface)] hover:[border-color:var(--c-primary)]'
const CELL_TODAY = 'cl-cal-cell cl-cal-cell--today relative flex min-h-20 flex-col gap-[0.15rem] overflow-visible rounded-sm p-[0.45rem_0.5rem] [transition:border-color_0.15s,background_0.15s] to-760:min-h-14 to-760:p-[0.3rem] [background:var(--c-primary-l)] [border:1px_solid_var(--c-primary)]'
const CELL_TODAY_HAS = 'cl-cal-cell cl-cal-cell--today cl-cal-cell--has relative flex min-h-20 flex-col gap-[0.15rem] overflow-visible rounded-sm p-[0.45rem_0.5rem] [transition:border-color_0.15s,background_0.15s] to-760:min-h-14 to-760:p-[0.3rem] [background:var(--c-primary-l)] [border:1px_solid_var(--c-primary)] hover:[background:var(--c-surface)] hover:[border-color:var(--c-primary)]'
const CELL_EMPTY = 'cl-cal-cell cl-cal-cell--empty relative flex min-h-20 flex-col gap-[0.15rem] overflow-visible rounded-sm p-[0.45rem_0.5rem] [transition:border-color_0.15s,background_0.15s] to-760:min-h-14 to-760:p-[0.3rem] [background:transparent] [border:1px_solid_transparent]'
const DAY_NUM = 'cl-cal-day-num flex h-6 w-6 items-center justify-center rounded-[50%] text-[0.75rem] [font-weight:600] [line-height:1] text-text-2'
const DAY_NUM_TODAY = 'cl-cal-day-num flex h-6 w-6 items-center justify-center rounded-[50%] text-[0.75rem] [font-weight:600] [line-height:1] text-on-primary [background:var(--c-primary)]'
const AMOUNT_INCOME = 'cl-cal-amount income text-[0.7rem] wrap-anywhere [font-weight:600] [line-height:1.1] to-760:hidden text-income'
const AMOUNT_EXPENSE = 'cl-cal-amount expense text-[0.7rem] wrap-anywhere [font-weight:600] [line-height:1.1] to-760:hidden text-expense'
const BUBBLE = 'cl-cal-bubble h-[8px] w-[8px] shrink-0 cursor-default rounded-[50%]'
const TIP_AMT_INCOME = 'cl-cal-tooltip-amt income text-[0.85rem] whitespace-nowrap [font-weight:600] text-income'
const TIP_AMT_EXPENSE = 'cl-cal-tooltip-amt expense text-[0.85rem] whitespace-nowrap [font-weight:600] text-expense'
const TOTAL_INCOME = 'income text-income [font-weight:600]'
const TOTAL_EXPENSE = 'expense text-expense [font-weight:600]'

interface Props {
  items: RT[]
  viewYear: number
  viewMonth: number
  onDelete: (rt: RT) => void
}

/**
 * Month grid of the recurring transactions. A day with entries is one real button (keyboard, aria-expanded) that opens a popover
 * with the entries; the popover closes on Esc and on a click outside, so the remove button inside it stays reachable.
 */
export default function RecurringCalendar({ items, viewYear, viewMonth, onDelete }: Props) {
  const { t } = useTranslation('transactions')
  const now = new Date()
  const daysInMonth = new Date(viewYear, viewMonth + 1, 0).getDate()
  const startOffset = (new Date(viewYear, viewMonth, 1).getDay() + 6) % 7 // Mon = 0 … Sun = 6

  const cells: (number | null)[] = [
    ...Array<null>(startOffset).fill(null),
    ...Array.from({ length: daysInMonth }, (_, i) => i + 1),
  ]
  while (cells.length % 7 !== 0) cells.push(null)

  const [openDay, setOpenDay] = useState<number | null>(null)
  const popoverRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (openDay === null) return
    const onMouseDown = (e: MouseEvent) => {
      const target = e.target as Node
      if (popoverRef.current && !popoverRef.current.contains(target) && !(target as HTMLElement).closest?.('.cl-cal-hit')) setOpenDay(null)
    }
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpenDay(null)
    }
    document.addEventListener('mousedown', onMouseDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('mousedown', onMouseDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [openDay])

  return (
    <div className="cl-cal-grid grid grid-cols-[repeat(7,minmax(0,1fr))] gap-[3px] overflow-visible p-[1rem_1rem_1.25rem] to-760:gap-[2px] to-760:p-2">
      {Array.from({ length: 7 }, (_, i) => (
        <div key={i} className="cl-cal-weekday p-[0.35rem_0] text-center text-[0.7rem] text-text-3 uppercase [font-weight:600] [letter-spacing:0.06em]">{weekdayShort(i)}</div>
      ))}
      {cells.map((day, i) => {
        if (!day) return <div key={`e${i}`} className={CELL_EMPTY} />
        const dayItems = getDayItems(items, day, daysInMonth, viewYear, viewMonth)
        const has = dayItems.length > 0
        const income = dayItems.filter((r) => r.type === 'Income').reduce((s, r) => s + r.amount, 0)
        const expense = dayItems.filter((r) => r.type === 'Expense').reduce((s, r) => s + r.amount, 0)
        const net = income - expense
        const isToday = now.getFullYear() === viewYear && now.getMonth() === viewMonth && now.getDate() === day
        const isOpen = openDay === day
        const dateLabel = t('recurring.dayLabel', { day, month: monthName(viewMonth) })
        const netText = `${net >= 0 ? '+' : '−'}${money(Math.abs(net))}`
        return (
          <div
            key={day}
            data-col={i % 7}
            data-row={Math.floor(i / 7)}
            className={isToday ? (has ? CELL_TODAY_HAS : CELL_TODAY) : has ? CELL_HAS : CELL}
          >
            {has && (
              <button
                type="button"
                className="cl-cal-hit absolute inset-0 z-1 cursor-pointer rounded-[inherit] p-0 [background:transparent] [border:none] focus-visible:[outline-offset:-2px]"
                aria-expanded={isOpen}
                aria-label={t('recurring.dayCell', { count: dayItems.length, date: dateLabel, net: netText })}
                onClick={() => setOpenDay(isOpen ? null : day)}
              />
            )}
            <span className={isToday ? DAY_NUM_TODAY : DAY_NUM}>{day}</span>
            {has && (
              <>
                <span className={net >= 0 ? AMOUNT_INCOME : AMOUNT_EXPENSE}>{netText}</span>
                <div className="cl-cal-dots mt-auto flex flex-wrap gap-[3px] pt-[0.3rem]" aria-hidden>
                  {dayItems.map((r) => (
                    <span key={r.id} className={BUBBLE} style={{ background: dotColor(r) }} />
                  ))}
                </div>
                {isOpen && (
                  <div className="cl-cal-tooltip z-100 flex w-max max-w-[min(340px,calc(100vw_-_2rem))] min-w-[260px] flex-col gap-[0.4rem] rounded-md p-[0.65rem_0.85rem] [background:var(--c-surface)] [border:1px_solid_var(--c-border)] [box-shadow:var(--s-lg)]" ref={popoverRef} role="group" aria-label={dateLabel}>
                    <div className="cl-cal-tooltip-title pb-[0.4rem] text-[0.72rem] text-text-3 uppercase [border-bottom:1px_solid_var(--c-border-l)] [font-weight:600] [letter-spacing:0.05em]">{dateLabel}</div>
                    {dayItems.map((r) => (
                      <div key={r.id} className="cl-cal-tooltip-row flex items-center gap-2">
                        <span className={BUBBLE} style={{ background: dotColor(r) }} aria-hidden />
                        <span className="cl-cal-tooltip-name min-w-0 flex-1 text-[0.85rem] text-text wrap-anywhere">{r.description}</span>
                        <span className={r.type === 'Income' ? TIP_AMT_INCOME : TIP_AMT_EXPENSE}>{signed(r.type, r.amount)}</span>
                        <Tip label={t('recurring.remove', { name: r.description })} side="top">
                          <button
                            type="button"
                            className={TX_ACT_DANGER}
                            aria-label={t('recurring.remove', { name: r.description })}
                            onClick={() => { onDelete(r); setOpenDay(null) }}
                          >
                            <Trash2 size={15} aria-hidden />
                          </button>
                        </Tip>
                      </div>
                    ))}
                    {dayItems.length > 1 && (
                      <div className="cl-cal-tooltip-total pt-[0.4rem] text-[0.8rem] text-text-3 [border-top:1px_solid_var(--c-border-l)]">
                        {t('recurring.total')}: <span className={net >= 0 ? TOTAL_INCOME : TOTAL_EXPENSE}>{netText}</span>
                      </div>
                    )}
                  </div>
                )}
              </>
            )}
          </div>
        )
      })}
    </div>
  )
}
