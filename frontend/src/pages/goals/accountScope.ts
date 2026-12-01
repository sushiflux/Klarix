import type { AccountSummary } from '../../api/accounts'

// Pure helpers of the optional account on savings goals and loans (pages/Goals.tsx, pages/Debts.tsx, their cards and forms).

/** The server omits a missing account, so an item without one has `accountId === undefined` (null is accepted as well). */
interface WithAccount {
  accountId?: number | null
}

/**
 * The same rule as `GET /api/goals?accountId=N` and `/api/debts?accountId=N`: the items of that account plus the items without an
 * account; no account id (null = "Alle Konten") keeps everything. Used for the dev mock data, the server does it for real data.
 */
export function filterByAccount<T extends WithAccount>(items: readonly T[], accountId: number | null): T[] {
  if (accountId === null) return [...items]
  return items.filter((item) => item.accountId == null || item.accountId === accountId)
}

/** Name of the account an item belongs to, or undefined when it has none (or the account is not in the list, e.g. while loading). */
export function accountNameOf(accounts: readonly AccountSummary[], accountId: number | null | undefined): string | undefined {
  if (accountId == null) return undefined
  return accounts.find((s) => s.account.id === accountId)?.account.name
}

export interface AccountOption {
  value: string
  label: string
}

/** Choices of the account field: "no account" first (empty value), then the accounts in the order given (creation order). */
export function accountOptions(accounts: readonly AccountSummary[], noneLabel: string): AccountOption[] {
  return [{ value: '', label: noneLabel }, ...accounts.map((s) => ({ value: String(s.account.id), label: s.account.name }))]
}

/**
 * Field value for an item's account: the id as text, or '' for none. An account that is not in the list (deleted meanwhile) counts as
 * none, so the select never shows a choice that does not exist.
 */
export function accountFieldValue(accounts: readonly AccountSummary[], accountId: number | null | undefined): string {
  return accountId != null && accounts.some((s) => s.account.id === accountId) ? String(accountId) : ''
}

/**
 * Longest answer the server gives at the account field (400 validation_failed, `fields.accountId`, with the largest possible id). The
 * server answers in the UI language (Accept-Language), so the German and the English text are both reserved: nothing moves in either.
 */
export const ACCOUNT_SERVER_RESERVE = [
  'Das gewählte Konto (Id 2147483647) wurde nicht gefunden oder gehört nicht zu dir.',
  'The selected account (Id 2147483647) was not found or does not belong to you.',
]

/** Back from the field value to what the server expects: the account id, or null for "no account". */
export function accountFromField(value: string): number | null {
  return /^\d+$/.test(value) ? Number(value) : null
}
