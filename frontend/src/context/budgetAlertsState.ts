import { createContext, useContext } from 'react'

// "Something changed that the budget badge of the sidebar shows": the budget page calls invalidate() after it saved or deleted a budget,
// the sidebar reloads its count when `version` changes. No polling: the count is also reloaded on every navigation and account change.
export interface BudgetAlertsCtx {
  version: number
  invalidate: () => void
}

export const BudgetAlertsContext = createContext<BudgetAlertsCtx>({ version: 0, invalidate: () => {} })
export const useBudgetAlerts = () => useContext(BudgetAlertsContext)
