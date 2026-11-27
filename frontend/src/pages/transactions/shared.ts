import type { TFunction } from 'i18next'
import * as txApi from '../../api/transactions'
import * as recurApi from '../../api/recurringTransactions'
import * as catApi from '../../api/categories'
import * as accApi from '../../api/accounts'
import { formatDate, formatNumber } from '../../i18n/format'

export type Tx = txApi.Transaction
export type Cat = catApi.Category
export type Acc = accApi.AccountSummary
export type RT = recurApi.RecurringTransaction
export type Suggestion = recurApi.RecurringSuggestion

/** Money in the active UI language (EUR, two decimals). */
export const money = (n: number) =>
  formatNumber(n, { style: 'currency', currency: 'EUR', minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Signed amount for a transaction type: "+12,00 €" / "−12,00 €". */
export const signed = (type: 'Income' | 'Expense', amount: number) => `${type === 'Income' ? '+' : '−'}${money(amount)}`

/** Month name by index (0-11) in the active language. */
export const monthName = (month: number, style: 'long' | 'short' = 'long') => formatDate(new Date(2024, month, 1), { month: style })

/** Short weekday by index (0 = Monday). 2024-01-01 is a Monday. */
export const weekdayShort = (index: number) => formatDate(new Date(2024, 0, 1 + index), { weekday: 'short' })

export const dayKey = (dateStr: string) => new Date(dateStr).toDateString()

const sameDay = (a: Date, b: Date) =>
  a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate()

/** Heading of a day group in the list: "Heute", "Gestern" or the full date. */
export function dayLabel(dateStr: string, t: TFunction): string {
  const d = new Date(dateStr)
  const today = new Date()
  if (sameDay(d, today)) return t('table.today')
  const yesterday = new Date(today)
  yesterday.setDate(today.getDate() - 1)
  if (sameDay(d, yesterday)) return t('table.yesterday')
  return formatDate(d, { weekday: 'short', day: 'numeric', month: 'long', year: 'numeric' })
}

// Rough client-side replica of TransactionMatching.NormalizePattern in the backend (first 4 alphabetic words, lowercase).
// It only decides which row gets the "recurring?" badge; the exact matching happens on the server.
function normalizePatternClient(desc: string): string {
  const clean = desc.toLowerCase().replace(/[^a-zäöüß]+/g, ' ')
  return clean.split(' ').filter(Boolean).slice(0, 4).join(' ')
}

export function findSuggestionForTx(tx: Tx, suggestions: Suggestion[]): Suggestion | null {
  const pattern = normalizePatternClient(tx.description)
  if (!pattern) return null
  return suggestions.find((s) => s.pattern === pattern && Math.abs(s.amount - tx.amount) <= s.amount * 0.02) ?? null
}

// Every active recurring item falls due monthly on its day. If a real booking was found for that month, the booked day wins
// (monthlyOverrides); dayOfMonth itself stays unchanged in the database.
function effectiveDay(rt: RT, viewYear: number, viewMonth: number, daysInMonth: number): number | null {
  if (rt.dayOfMonth == null) return null
  const monthKey = `${viewYear}-${String(viewMonth + 1).padStart(2, '0')}`
  const override = rt.monthlyOverrides?.[monthKey]
  return Math.min(override ?? rt.dayOfMonth, daysInMonth)
}

export function getDayItems(items: RT[], day: number, daysInMonth: number, viewYear: number, viewMonth: number): RT[] {
  return items.filter((rt) => rt.isActive && effectiveDay(rt, viewYear, viewMonth, daysInMonth) === day)
}

/** Colour of a recurring item's dot: its category colour, else a semantic token. */
export const dotColor = (rt: RT) => rt.categoryColor ?? (rt.type === 'Income' ? 'var(--c-income)' : 'var(--c-expense)')

// ─── URL helpers ────────────────────────────────────────────────────────────

/** Comma separated query value to a list (empty entries dropped). */
export const csv = (value: string | null): string[] => (value ? value.split(',').filter(Boolean) : [])

/** Month in the URL as "YYYY-MM"; anything else falls back to the current month. */
export function parseMonthParam(value: string | null, now = new Date()): { year: number; month: number } {
  const m = value ? /^(\d{4})-(\d{2})$/.exec(value) : null
  if (m) {
    const month = Number(m[2]) - 1
    if (month >= 0 && month <= 11) return { year: Number(m[1]), month }
  }
  return { year: now.getFullYear(), month: now.getMonth() }
}

export const monthParam = (year: number, month: number) => `${year}-${String(month + 1).padStart(2, '0')}`
