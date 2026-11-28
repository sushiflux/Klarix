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
  /** What the balance tile shows: plain + pending + recurring forecast. */
  current: number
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
    return { plain: mockBalance, pendingOnly: 0, upcoming: 0, recurring: recurringForecast, current: mockBalance + recurringForecast, includedTotal }
  }
  const scope = selectedId === null ? accounts.filter((s) => included.includes(s.account.id)) : accounts.filter((s) => s.account.id === selectedId)
  const plain = scope.reduce((sum, s) => sum + (s.bankBalance ?? (s.account.currentBalance ?? 0) + s.balance), 0)
  const pending = scope.reduce((sum, s) => sum + (s.pendingAmount ?? 0), 0)
  const upcoming = scope.reduce((sum, s) => sum + (s.upcomingAmount ?? 0), 0)
  return { plain, pendingOnly: pending - upcoming, upcoming, recurring: recurringForecast, current: plain + pending + recurringForecast, includedTotal }
}
