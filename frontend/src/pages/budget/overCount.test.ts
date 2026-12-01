import { describe, expect, it } from 'vitest'
import { badgeLabel, countOverBudgets, isOverBudget, monthYearOf } from './overCount'

// Invented amounts
describe('budgets over their plan', () => {
  it('is over only when the spending is higher than the plan', () => {
    expect(isOverBudget(120.01, 120)).toBe(true)
    expect(isOverBudget(120, 120)).toBe(false)
    expect(isOverBudget(80, 120)).toBe(false)
  })

  it('counts the budgets that are over, in any mix', () => {
    const items = [
      { plannedAmount: 200, actual: 250 },
      { plannedAmount: 100, actual: 100 },
      { plannedAmount: 50, actual: 12.5 },
      { plannedAmount: 300, actual: 300.5 },
    ]
    expect(countOverBudgets(items)).toBe(2)
  })

  it('is 0 without budgets and when nothing is over', () => {
    expect(countOverBudgets([])).toBe(0)
    expect(countOverBudgets([{ plannedAmount: 10, actual: 0 }, { plannedAmount: 0, actual: 0 }])).toBe(0)
  })

  it('spending without any plan counts as over (like the status of the card)', () => {
    expect(countOverBudgets([{ plannedAmount: 0, actual: 5 }])).toBe(1)
  })
})

describe('month asked for', () => {
  it('uses the calendar month (1 to 12) and the year', () => {
    expect(monthYearOf(new Date(2026, 0, 31))).toEqual({ month: 1, year: 2026 })
    expect(monthYearOf(new Date(2026, 11, 1))).toEqual({ month: 12, year: 2026 })
  })
})

describe('badge text', () => {
  it('shows the number, and 99+ above 99', () => {
    expect(badgeLabel(1)).toBe('1')
    expect(badgeLabel(99)).toBe('99')
    expect(badgeLabel(100)).toBe('99+')
  })
})
