// Pure rules of the "budgets over their plan" count shown as a badge on the sidebar entry (components/Layout/useBudgetOverCount.ts)
// and of the status of a budget card (pages/Budget.tsx), so both always agree on what "over" means.

/** A budget is over when the actual spending is higher than the planned amount (equal is still within the plan). */
export const isOverBudget = (actual: number, planned: number): boolean => actual > planned

export interface BudgetAmounts {
  plannedAmount: number
  actual: number
}

/** How many of the budgets are over their plan. */
export const countOverBudgets = (items: readonly BudgetAmounts[]): number =>
  items.reduce((n, b) => (isOverBudget(b.actual, b.plannedAmount) ? n + 1 : n), 0)

/** Month (1 to 12) and year of a date, the way the budget request (month and year parameters) expects them. */
export const monthYearOf = (now: Date): { month: number; year: number } => ({ month: now.getMonth() + 1, year: now.getFullYear() })

/** The most the small badge can show without growing; above it reads "99+" (the full number stays in the spoken text). */
export const BADGE_MAX = 99
export const badgeLabel = (count: number): string => (count > BADGE_MAX ? `${BADGE_MAX}+` : String(count))
