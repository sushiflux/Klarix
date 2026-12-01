import { useEffect, useState } from 'react'
import { useLocation } from 'react-router'
import { getByMonth } from '../../api/budgets'
import { useBudgetAlerts } from '../../context/budgetAlertsState'
import { useDevMode } from '../../context/DevModeContext'
import { MOCK_DASHBOARD_DATA } from '../../dev/mockData'
import { useSelectedAccountId } from '../../hooks/useSelectedAccountId'
import { countOverBudgets, monthYearOf } from '../../pages/budget/overCount'

const MOCK_COUNT = countOverBudgets(MOCK_DASHBOARD_DATA.budgetProgress.map((b) => ({ plannedAmount: b.planned, actual: b.actual })))

/**
 * Number of budgets of the current month whose spending is over the plan, for the account selected right now ("Alle Konten" = all).
 * Loaded again on every navigation (the path), when the account choice changes and when the budget page saved or deleted a budget;
 * there is no polling. It is background work: a failed request keeps the last number and says nothing (the budget page reports its own
 * errors). `enabled` is false while the budgets are switched off or no account exists: the count is 0 then.
 */
export function useBudgetOverCount(enabled: boolean): number {
  const { isMockActive } = useDevMode()
  const { ready, selectedId } = useSelectedAccountId()
  const { pathname } = useLocation()
  const { version } = useBudgetAlerts()
  const [count, setCount] = useState(0)

  useEffect(() => {
    if (!enabled || !ready || isMockActive) return
    let cancelled = false
    const { month, year } = monthYearOf(new Date())
    getByMonth(month, year, selectedId)
      .then((items) => { if (!cancelled && Array.isArray(items)) setCount(countOverBudgets(items)) })
      .catch(() => { /* silent: the count is background work */ })
    return () => { cancelled = true }
  }, [enabled, ready, isMockActive, selectedId, pathname, version])

  if (!enabled) return 0
  return isMockActive ? MOCK_COUNT : count
}
