import { describe, expect, it } from 'vitest'
import type { AccountSummary } from '../../api/accounts'
import { balanceLines, computeBalances, reservedBalanceLines } from './balance'

const summary = (id: number, over: Partial<AccountSummary> = {}): AccountSummary => ({
  account: { id, userId: 1, name: `Konto ${id}`, type: 'Girokonto', color: '#336699', isDefault: false },
  balance: 0,
  isBankLinked: false,
  ...over,
})

const compute = (accounts: AccountSummary[], recurringForecast = 0, selectedId: number | null = null) =>
  computeBalances({ accounts, included: accounts.map((s) => s.account.id), selectedId, recurringForecast, mockBalance: null })

// A positive booked balance that the pending items turn negative, part of them announced direct debits
const bankAccount = summary(1, { bankBalance: 850.4, pendingAmount: -925.3, upcomingAmount: -45.2, isBankLinked: true })

describe('running balances of the balance tile', () => {
  it('shows booked, incl. pending and incl. upcoming direct debits as running balances, not as partial amounts', () => {
    const lines = balanceLines(compute([bankAccount]))
    expect(lines.map((l) => l.key)).toEqual(['booked', 'pending', 'upcoming'])
    expect(lines[0].amount).toBeCloseTo(850.4, 2)
    expect(lines[1].amount).toBeCloseTo(-29.7, 2)
    expect(lines[2].amount).toBeCloseTo(-74.9, 2)
  })

  it('keeps the big number at the last running balance', () => {
    const b = compute([bankAccount])
    expect(b.current).toBeCloseTo(-74.9, 2)
    expect(b.current).toBeCloseTo(balanceLines(b).at(-1)!.amount, 2)
  })

  it('adds the recurring forecast as the last running balance and only when there is one', () => {
    const without = balanceLines(compute([bankAccount]))
    expect(without.some((l) => l.key === 'recurring')).toBe(false)

    const b = compute([bankAccount], -245.5)
    const lines = balanceLines(b)
    expect(lines.map((l) => l.key)).toEqual(['booked', 'pending', 'upcoming', 'recurring'])
    expect(lines[3].amount).toBeCloseTo(-320.4, 2)
    expect(b.current).toBeCloseTo(-320.4, 2)
  })

  it('leaves out the steps that do not exist', () => {
    // only pending items, no announced direct debit
    const onlyPending = compute([summary(1, { bankBalance: 500, pendingAmount: -20, upcomingAmount: 0, isBankLinked: true })])
    expect(balanceLines(onlyPending).map((l) => l.key)).toEqual(['booked', 'pending'])
    // only an announced direct debit, nothing else pending
    const onlyUpcoming = compute([summary(1, { bankBalance: 500, pendingAmount: -20, upcomingAmount: -20, isBankLinked: true })])
    const lines = balanceLines(onlyUpcoming)
    expect(lines.map((l) => l.key)).toEqual(['booked', 'upcoming'])
    expect(lines[1].amount).toBeCloseTo(480, 2)
  })

  it('shows nothing for an account without pending items and without a forecast (no bank sync)', () => {
    const manual = summary(2, { balance: 40, account: { ...summary(2).account, currentBalance: 100 } })
    const b = compute([manual])
    expect(b.plain).toBe(140)
    expect(b.current).toBe(140)
    expect(balanceLines(b)).toEqual([])
    expect(reservedBalanceLines(b)).toEqual([])
  })

  it('does not mistake float noise of the subtraction for a pending amount', () => {
    // pending - upcoming leaves about 1e-13 here
    const noisy = compute([summary(1, { bankBalance: 10, pendingAmount: -0.3, upcomingAmount: -0.1 - 0.2, isBankLinked: true })])
    expect(balanceLines(noisy).map((l) => l.key)).toEqual(['booked', 'upcoming'])
  })

  it('sums the accounts of the scope and ignores the others when one account is selected', () => {
    const second = summary(2, { bankBalance: 300, pendingAmount: -50, upcomingAmount: 0, isBankLinked: true })
    const all = compute([bankAccount, second])
    expect(all.plain).toBeCloseTo(1150.4, 2)
    expect(all.withPending).toBeCloseTo(1150.4 - 880.1 - 50, 2)
    const one = compute([bankAccount, second], 0, 2)
    expect(one.plain).toBe(300)
    expect(one.current).toBe(250)
  })

  it('reserves the room of the lines that can still appear', () => {
    // bank-linked account without pending items yet: a sync can bring them
    const idle = compute([summary(1, { bankBalance: 100, isBankLinked: true })])
    expect(balanceLines(idle)).toEqual([])
    expect(reservedBalanceLines(idle)).toEqual(['booked', 'pending', 'upcoming'])
    // with a recurring forecast it is the fourth line
    expect(reservedBalanceLines(compute([bankAccount], -5))).toEqual(['booked', 'pending', 'upcoming', 'recurring'])
    // an account without a bank: only the forecast can add lines
    const manual = summary(3)
    expect(reservedBalanceLines(compute([manual], -5))).toEqual(['booked', 'recurring'])
  })
})
