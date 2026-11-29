import type { AccountSummary } from '../../api/accounts'
import { STORAGE_KEYS } from '../../storage/keys'

const BALANCE_KEY = STORAGE_KEYS.balanceAccounts

/** Accounts that count towards the total balance (stored per browser; older formats are reduced to plain account ids). */
export function loadIncluded(accounts: AccountSummary[]): number[] {
  const allIds = accounts.map((s) => s.account.id)
  try {
    const raw = localStorage.getItem(BALANCE_KEY)
    if (!raw) return allIds
    const parsed: unknown = JSON.parse(raw)
    if (Array.isArray(parsed) && parsed.length > 0 && typeof parsed[0] === 'number') {
      const ids = parsed as number[]
      return accounts.filter((s) => ids.includes(s.account.id)).map((s) => s.account.id)
    }
    // Former { kind, id } objects from the time with shared accounts: only the personal ones remain
    if (Array.isArray(parsed) && parsed.length > 0 && typeof parsed[0] === 'object') {
      const entries = parsed as { kind: string; id: number }[]
      return entries.filter((e) => e.kind === 'personal' && accounts.some((s) => s.account.id === e.id)).map((e) => e.id)
    }
    return allIds
  } catch {
    return allIds
  }
}

export function saveIncluded(ids: number[]) {
  try {
    localStorage.setItem(BALANCE_KEY, JSON.stringify(ids))
  } catch {
    /* storage refused: the choice only lasts for this visit */
  }
}

export interface Balances {
  /** Balance of the accounts in scope according to the bank or the books, without pending items. */
  plain: number
  /** Signed net amount of pending (not yet booked) items; already deducted from the available balance. */
  pendingOnly: number
  /** Part of the pending amount that belongs to announced direct debits that fall due later. */
  upcoming: number
  recurring: number
  /** Running balance after the pending items without the upcoming direct debits: plain + pendingOnly. */
  withPending: number
  /** Running balance after all pending items including the upcoming direct debits: plain + pending. */
  withUpcoming: number
  /** What the balance tile shows (the last running balance): plain + pending + recurring forecast. */
  current: number
  /** True when a bank-linked account is in scope, so pending items and upcoming direct debits can show up after a sync. */
  bankLinked: boolean
  /** Sum of the booked balances of the accounts that count towards the total (shown in the settings dialog). */
  includedTotal: number
}

export function computeBalances(opts: {
  accounts: AccountSummary[]
  included: number[]
  selectedId: number | null
  recurringForecast: number
  mockBalance: number | null
}): Balances {
  const { accounts, included, selectedId, recurringForecast, mockBalance } = opts
  const includedTotal = accounts.filter((s) => included.includes(s.account.id)).reduce((sum, s) => sum + s.balance, 0)
  if (mockBalance !== null) {
    return {
      plain: mockBalance, pendingOnly: 0, upcoming: 0, recurring: recurringForecast, withPending: mockBalance, withUpcoming: mockBalance,
      current: mockBalance + recurringForecast, bankLinked: false, includedTotal,
    }
  }
  const scope = selectedId === null ? accounts.filter((s) => included.includes(s.account.id)) : accounts.filter((s) => s.account.id === selectedId)
  const plain = scope.reduce((sum, s) => sum + (s.bankBalance ?? (s.account.currentBalance ?? 0) + s.balance), 0)
  const pending = scope.reduce((sum, s) => sum + (s.pendingAmount ?? 0), 0)
  const upcoming = scope.reduce((sum, s) => sum + (s.upcomingAmount ?? 0), 0)
  const pendingOnly = pending - upcoming
  return {
    plain, pendingOnly, upcoming, recurring: recurringForecast,
    withPending: plain + pendingOnly, withUpcoming: plain + pending, current: plain + pending + recurringForecast,
    bankLinked: scope.some((s) => s.isBankLinked), includedTotal,
  }
}

/** The running balances under the big number, in the order of a bank app. */
export type BalanceLineKey = 'booked' | 'pending' | 'upcoming' | 'recurring'

export interface BalanceLine {
  key: BalanceLineKey
  /** The running balance after this step (not the partial amount of the step). */
  amount: number
}

/** A partial amount counts as present from half a cent; float noise from the subtraction (pending - upcoming) does not. */
const present = (n: number) => Math.abs(n) >= 0.005

/**
 * Running balances like the bank app: booked, then incl. pending (without the upcoming direct debits), then incl. upcoming
 * direct debits, then incl. the recurring forecast. Empty when no step beyond the booked balance exists, so accounts without
 * pending items and without a forecast keep the plain tile.
 */
export function balanceLines(b: Balances): BalanceLine[] {
  const hasPending = present(b.pendingOnly)
  const hasUpcoming = present(b.upcoming)
  const hasRecurring = present(b.recurring)
  if (!hasPending && !hasUpcoming && !hasRecurring) return []
  const lines: BalanceLine[] = [{ key: 'booked', amount: b.plain }]
  if (hasPending) lines.push({ key: 'pending', amount: b.withPending })
  if (hasUpcoming) lines.push({ key: 'upcoming', amount: b.withUpcoming })
  if (hasRecurring) lines.push({ key: 'recurring', amount: b.current })
  return lines
}

/**
 * The lines the tile keeps room for while they are not shown yet: with a bank-linked account in scope a sync can bring pending
 * items and direct debits at any time, and a recurring forecast shows as soon as there is one. Nothing below the tile moves
 * when such a line appears (rigid layout). Empty when no line can appear.
 */
export function reservedBalanceLines(b: Balances): BalanceLineKey[] {
  const hasRecurring = present(b.recurring)
  const keys: BalanceLineKey[] = []
  if (b.bankLinked) keys.push('booked', 'pending', 'upcoming')
  else if (hasRecurring) keys.push('booked')
  if (hasRecurring) keys.push('recurring')
  return keys
}
