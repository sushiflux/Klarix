import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useAuth } from './AuthContext'
import { getAll, type AccountSummary } from '../api/accounts'
import { AccountsContext, type AccountsCtx } from './accountsState'

interface Answer {
  has: boolean
  accounts: AccountSummary[]
}

// Existence of accounts (and the list for the shared account selection, oldest first); on a load error show every navigation entry
// rather than hiding them for good: one failed request must not disable the navigation.
async function loadAccounts(): Promise<Answer> {
  try {
    const list = await getAll()
    const accounts = Array.isArray(list) ? [...list].sort((a, b) => a.account.id - b.account.id) : []
    return { has: accounts.length > 0, accounts }
  } catch {
    return { has: true, accounts: [] }
  }
}

export function AccountsPresenceProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const userId = user?.userId ?? null
  // The answer is tied to the user it was loaded for. `loading` is derived: true for a signed-in user until the first answer
  // arrived (an F5 therefore never sees "no accounts" and is not sent to /accounts), false without a user.
  const [answer, setAnswer] = useState<({ userId: number } & Answer) | null>(null)

  useEffect(() => {
    if (userId === null) return
    let cancelled = false
    loadAccounts().then((a) => { if (!cancelled) setAnswer({ userId, ...a }) })
    return () => { cancelled = true }
  }, [userId])

  // For callers: Accounts.tsx calls it after an account was created or deleted so the sidebar updates at once
  const refresh = useCallback(async () => {
    if (userId === null) return
    setAnswer({ userId, ...(await loadAccounts()) })
  }, [userId])

  const hasAnswer = answer !== null && answer.userId === userId
  const value = useMemo<AccountsCtx>(
    () => ({ hasAccounts: hasAnswer ? answer.has : false, loading: userId !== null && !hasAnswer, accounts: hasAnswer ? answer.accounts : [], refresh }),
    [hasAnswer, answer, userId, refresh],
  )

  return <AccountsContext.Provider value={value}>{children}</AccountsContext.Provider>
}
