import { useCallback, useEffect, useMemo } from 'react'
import { useSearchParams } from 'react-router'
import { useAccountsPresence } from '../context/AccountsContext'
import { useAuth } from '../context/AuthContext'
import type { AccountSummary } from '../api/accounts'
import { ALL_ACCOUNTS, readRemembered, remember, resolveSelection } from './accountSelection'
import { useUrlPatch } from './useUrlParams'

export interface AccountSelection {
  /** The accounts in creation order (oldest first). */
  accounts: AccountSummary[]
  /** False until the account list of the signed-in user has arrived; pages wait with their account-dependent requests. */
  ready: boolean
  /** Selected account id, null = all accounts. With a single account that account is always selected. */
  selectedId: number | null
  selected: AccountSummary | undefined
  /** True when there is something to choose (at least two accounts). */
  canChoose: boolean
  /** Chooses an account (null = all accounts) for this page and for the pages opened afterwards. */
  select: (id: number | null) => void
}

/**
 * The account selection shared by Dashboard, Transactions and Budget. `?account=<id>` or `?account=all` in the address stays the
 * source of truth on each page (F5 keeps it). A page opened without a usable value takes the last choice of this user, else the
 * account created first; the resolved value is written back into the address once, so the address always says what is shown.
 */
export function useAccountSelection(): AccountSelection {
  const { accounts, loading } = useAccountsPresence()
  const { user } = useAuth()
  const userId = user?.userId ?? null
  const [params] = useSearchParams()
  const patch = useUrlPatch()
  const param = params.get('account')

  const ready = !loading && userId !== null // (userId is only null without a signed-in user)
  const ids = useMemo(() => accounts.map((s) => s.account.id), [accounts])
  const resolved = useMemo(
    () => (ready && userId !== null ? resolveSelection(ids, param, () => readRemembered(userId)) : { id: null, param: null }),
    [ready, ids, param, userId],
  )

  // The address and the memory follow the resolved value (a stale or missing ?account= is replaced, not pushed)
  const canChoose = ids.length > 1
  useEffect(() => {
    if (!ready || userId === null || resolved.param === null) return
    if (param !== resolved.param) patch({ account: resolved.param })
    if (canChoose) remember(userId, resolved.param)
  }, [ready, resolved.param, param, canChoose, userId, patch])

  const select = useCallback(
    (id: number | null) => {
      const value = id === null ? ALL_ACCOUNTS : String(id)
      if (userId !== null) remember(userId, value)
      patch({ account: value })
    },
    [userId, patch],
  )

  const selected = resolved.id === null ? undefined : accounts.find((s) => s.account.id === resolved.id)
  return { accounts, ready, selectedId: resolved.id, selected, canChoose, select }
}
