import { createContext, useContext } from 'react'

// Only the existence of accounts is tracked globally (the full account data is loaded by Accounts.tsx itself): the sidebar hides
// "Dashboard"/"Finanzen" while no account exists. refresh() is called after an account was created or deleted.
export interface AccountsCtx {
  hasAccounts: boolean
  /** True from the first render of a signed-in user until the first answer arrived, so "no accounts" never looks final too early. */
  loading: boolean
  refresh: () => Promise<void>
}

export const AccountsContext = createContext<AccountsCtx>({ hasAccounts: false, loading: true, refresh: async () => {} })
export const useAccountsPresence = () => useContext(AccountsContext)
