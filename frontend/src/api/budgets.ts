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

export const getByMonth = (month: number, year: number) =>
  api.get<BudgetItem[]>('/budgets', { params: { month, year } }).then((r) => r.data)

export const upsert = (data: { categoryId: number; plannedAmount: number; month: number; year: number }) =>
  api.put('/budgets', data)

export const remove = (id: number) =>
  api.delete(`/budgets/${id}`)
