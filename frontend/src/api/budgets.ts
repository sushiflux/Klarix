import api from './client'

export interface BudgetItem {
  id: number
  categoryId: number
  plannedAmount: number
  month: number
  year: number
  actual: number
  category?: { id: number; name: string; color: string; icon: string }
}

/** `accountId` limits the actual spending (`actual`) to the transactions of that account; the planned amounts are the same for every account. */
export const getByMonth = (month: number, year: number, accountId?: number | null) =>
  api.get<BudgetItem[]>('/budgets', { params: { month, year, ...(accountId != null ? { accountId } : {}) } }).then((r) => r.data)

export const upsert = (data: { categoryId: number; plannedAmount: number; month: number; year: number }) =>
  api.put('/budgets', data)

export const remove = (id: number) =>
  api.delete(`/budgets/${id}`)
