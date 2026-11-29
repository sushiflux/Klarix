import { STORAGE_KEYS } from '../storage/keys'

/**
 * Pure part of the shared account selection (hooks/useAccountSelection.ts), free of React so it can be tested without a DOM.
 *
 * A selection is written as the URL value `?account=<id>` or `?account=all`. A page that opens without a usable value takes the last
 * choice of the signed-in user (kept in the browser), and when there is none the account that was created first.
 */
export const ALL_ACCOUNTS = 'all'

export interface ResolvedSelection {
  /** Selected account id, null = all accounts (and also null while no account exists). */
  id: number | null
  /** The URL value that describes the selection; null while no account exists. */
  param: string | null
}

/**
 * Decides the selection. `ids` are the account ids in creation order (oldest first). The URL value wins when it is "all" or the id
 * of an existing account, then the remembered value (same rule: an id that no longer exists is ignored), then the first account.
 * With exactly one account there is nothing to choose: it is always the selection.
 */
export function resolveSelection(ids: readonly number[], param: string | null, remembered: () => string | null): ResolvedSelection {
  if (ids.length === 0) return { id: null, param: null }
  if (ids.length === 1) return { id: ids[0], param: String(ids[0]) }
  const accept = (value: string | null): string | null => {
    if (value === ALL_ACCOUNTS) return ALL_ACCOUNTS
    return value !== null && /^\d+$/.test(value) && ids.includes(Number(value)) ? value : null
  }
  const chosen = accept(param) ?? accept(remembered()) ?? String(ids[0])
  return { id: chosen === ALL_ACCOUNTS ? null : Number(chosen), param: chosen }
}

// ── Memory of the last choice ───────────────────────────────────────────────────────────────────

// Per user, so a second person on the same browser starts with their own choice. The in-memory copy is the fallback when the browser
// refuses its storage (private window, blocked site data): the choice then lasts until the page is reloaded.
const memory = new Map<number, string>()

function readStored(): Record<string, string> {
  try {
    const raw = localStorage.getItem(STORAGE_KEYS.accountSelection)
    const parsed: unknown = raw ? JSON.parse(raw) : {}
    return parsed !== null && typeof parsed === 'object' && !Array.isArray(parsed) ? (parsed as Record<string, string>) : {}
  } catch {
    return {}
  }
}

/** The last choice of this user ("all" or an account id as text), or null when there is none. */
export function readRemembered(userId: number): string | null {
  const stored = readStored()[String(userId)]
  return typeof stored === 'string' ? stored : (memory.get(userId) ?? null)
}

export function remember(userId: number, value: string): void {
  memory.set(userId, value)
  try {
    localStorage.setItem(STORAGE_KEYS.accountSelection, JSON.stringify({ ...readStored(), [String(userId)]: value }))
  } catch {
    /* storage refused: the memory copy above still carries the choice from page to page */
  }
}

/** For tests: forgets the in-memory copy. */
export function resetRememberedMemory(): void {
  memory.clear()
}
