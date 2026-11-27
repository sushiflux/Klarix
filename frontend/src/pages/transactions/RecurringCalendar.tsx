import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Trash2 } from 'lucide-react'
import Tip from '../../components/Layout/Tip'
import { dotColor, getDayItems, money, monthName, signed, weekdayShort, type RT } from './shared'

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
    <div className="cl-cal-grid">
      {Array.from({ length: 7 }, (_, i) => (
        <div key={i} className="cl-cal-weekday">{weekdayShort(i)}</div>
      ))}
      {cells.map((day, i) => {
        if (!day) return <div key={`e${i}`} className="cl-cal-cell cl-cal-cell--empty" />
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
            className={`cl-cal-cell${isToday ? ' cl-cal-cell--today' : ''}${has ? ' cl-cal-cell--has' : ''}`}
          >
            {has && (
              <button
                type="button"
                className="cl-cal-hit"
                aria-expanded={isOpen}
                aria-label={t('recurring.dayCell', { count: dayItems.length, date: dateLabel, net: netText })}
                onClick={() => setOpenDay(isOpen ? null : day)}
              />
            )}
            <span className="cl-cal-day-num">{day}</span>
            {has && (
              <>
                <span className={`cl-cal-amount ${net >= 0 ? 'income' : 'expense'}`}>{netText}</span>
                <div className="cl-cal-dots" aria-hidden>
                  {dayItems.map((r) => (
                    <span key={r.id} className="cl-cal-bubble" style={{ background: dotColor(r) }} />
                  ))}
                </div>
                {isOpen && (
                  <div className="cl-cal-tooltip" ref={popoverRef} role="group" aria-label={dateLabel}>
                    <div className="cl-cal-tooltip-title">{dateLabel}</div>
                    {dayItems.map((r) => (
                      <div key={r.id} className="cl-cal-tooltip-row">
                        <span className="cl-cal-bubble" style={{ background: dotColor(r) }} aria-hidden />
                        <span className="cl-cal-tooltip-name">{r.description}</span>
                        <span className={`cl-cal-tooltip-amt ${r.type === 'Income' ? 'income' : 'expense'}`}>{signed(r.type, r.amount)}</span>
                        <Tip label={t('recurring.remove', { name: r.description })} side="top">
                          <button
                            type="button"
                            className="cl-tx-act cl-tx-act--danger"
                            aria-label={t('recurring.remove', { name: r.description })}
                            onClick={() => { onDelete(r); setOpenDay(null) }}
                          >
                            <Trash2 size={15} aria-hidden />
                          </button>
                        </Tip>
                      </div>
                    ))}
                    {dayItems.length > 1 && (
                      <div className="cl-cal-tooltip-total">
                        {t('recurring.total')}: <span className={net >= 0 ? 'income' : 'expense'}>{netText}</span>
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
