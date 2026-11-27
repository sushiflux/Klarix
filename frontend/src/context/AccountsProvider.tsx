import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useAuth } from './AuthContext'
import { getAll } from '../api/accounts'
import { AccountsContext, type AccountsCtx } from './accountsState'

// Existence of accounts; on a load error show every navigation entry rather than hiding them for good: one failed request
// must not disable the navigation.
async function loadHasAccounts(): Promise<boolean> {
  try {
    const accounts = await getAll()
    return Array.isArray(accounts) && accounts.length > 0
  } catch {
    return true
  }
}

export function AccountsPresenceProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const userId = user?.userId ?? null
  // The answer is tied to the user it was loaded for. `loading` is derived: true for a signed-in user until the first answer
  // arrived (an F5 therefore never sees "no accounts" and is not sent to /accounts), false without a user.
  const [answer, setAnswer] = useState<{ userId: number; has: boolean } | null>(null)

  useEffect(() => {
    if (userId === null) return
    let cancelled = false
    loadHasAccounts().then((has) => { if (!cancelled) setAnswer({ userId, has }) })
    return () => { cancelled = true }
  }, [userId])

  // For callers: Accounts.tsx calls it after an account was created or deleted so the sidebar updates at once
  const refresh = useCallback(async () => {
    if (userId === null) return
    setAnswer({ userId, has: await loadHasAccounts() })
  }, [userId])

  const hasAnswer = answer !== null && answer.userId === userId
  const value = useMemo<AccountsCtx>(
    () => ({ hasAccounts: hasAnswer ? answer.has : false, loading: userId !== null && !hasAnswer, refresh }),
    [hasAnswer, answer, userId, refresh],
  )

  return <AccountsContext.Provider value={value}>{children}</AccountsContext.Provider>
}
