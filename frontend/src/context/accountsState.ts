import { createContext, useContext } from 'react'
import type { AccountSummary } from '../api/accounts'

// Only the existence of accounts is tracked globally (the full account data is loaded by Accounts.tsx itself): the sidebar hides
// the rows that need an account while none exists. refresh() is called after an account was created or deleted.
export interface AccountsCtx {
  hasAccounts: boolean
  /** True from the first render of a signed-in user until the first answer arrived, so "no accounts" never looks final too early. */
  loading: boolean
  /**
   * The accounts in creation order (ascending id), kept for the shared account selection (hooks/useAccountSelection.ts).
   * Empty while loading and when the request failed.
   */
  accounts: AccountSummary[]
  refresh: () => Promise<void>
}

export const AccountsContext = createContext<AccountsCtx>({ hasAccounts: false, loading: true, accounts: [], refresh: async () => {} })
export const useAccountsPresence = () => useContext(AccountsContext)
