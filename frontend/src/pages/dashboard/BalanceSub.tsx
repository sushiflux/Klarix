import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import type { BalanceLine, BalanceLineKey } from './balance'
import { money } from './format'

const ORDER: readonly BalanceLineKey[] = ['booked', 'pending', 'upcoming', 'recurring']

/** Widest amount a line can reasonably hold; only used to size the invisible room of a line that is not shown yet. */
const GHOST_AMOUNT = -99999.99

interface Props {
  /** Running balances to show (empty = nothing beyond the booked balance). */
  lines: BalanceLine[]
  /** Lines that can still appear (see `reservedBalanceLines`); they keep their room while empty. */
  reserve: BalanceLineKey[]
  /** Text of the tile while no running balance is shown (bank date, account type, account count). */
  rest: ReactNode
}

/**
 * Sub-lines of the balance tile as running balances, like the bank app: booked, incl. pending, incl. upcoming direct debits, incl.
 * recurring. Every line that can appear owns a slot whose height is reserved by an invisible copy of its text (`data-ghost`,
 * pseudo-element, not DOM text), so nothing moves or changes size when a line appears or disappears.
 */
export default function BalanceSub({ lines, reserve, rest }: Props) {
  const { t } = useTranslation('dashboard')
  const keys = ORDER.filter((k) => reserve.includes(k) || lines.some((l) => l.key === k))
  if (keys.length === 0) return <>{rest}</>
  return (
    <>
      {keys.map((key, i) => {
        const line = lines.find((l) => l.key === key)
        const text = (amount: number) => t(`kpi.run.${key}`, { amount: money(amount) })
        return (
          <div key={key} className="cl-statcard-subline cl-bal-slot" data-ghost={text(GHOST_AMOUNT)}>
            {line ? (
              <span className="cl-bal-slot-text" data-line={key}>{text(line.amount)}</span>
            ) : i === 0 && lines.length === 0 ? (
              <span className="cl-bal-slot-text">{rest}</span>
            ) : null}
          </div>
        )
      })}
    </>
  )
}
