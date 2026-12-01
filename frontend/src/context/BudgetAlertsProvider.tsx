import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { BudgetAlertsContext, type BudgetAlertsCtx } from './budgetAlertsState'

export function BudgetAlertsProvider({ children }: { children: ReactNode }) {
  const [version, setVersion] = useState(0)
  const invalidate = useCallback(() => setVersion((v) => v + 1), [])
  const value = useMemo<BudgetAlertsCtx>(() => ({ version, invalidate }), [version, invalidate])
  return <BudgetAlertsContext.Provider value={value}>{children}</BudgetAlertsContext.Provider>
}
