import api from './client'

export interface CategorySpendingChild {
  id: number
  name: string
  color: string
  amount: number
}

export interface CategorySpendingRow extends CategorySpendingChild {
  children: CategorySpendingChild[]
}

export interface DashboardData {
  balance: number
  income: number
  expenses: number
  incomeYtd: number
  expensesYtd: number
  recurringForecast: number
  categorySpending: CategorySpendingRow[]
  trend: { label: string; income: number; expenses: number }[]
  recentTransactions: {
    id: number
    description: string
    amount: number
    date: string
    notes?: string
    type: 'Income' | 'Expense'
    category?: { name: string; color: string; icon: string }
  }[]
  budgetProgress: {
    categoryName: string
    categoryColor: string
    planned: number
    actual: number
    children: CategorySpendingChild[]
  }[]
}

export const get = (accountId?: number, months?: number, catMonths?: number, from?: string, to?: string) =>
  api.get<DashboardData>('/dashboard', {
    params: {
      ...(accountId  ? { accountId }  : {}),
      ...(months     ? { months }     : {}),
      ...(catMonths  ? { catMonths }  : {}),
      ...(from && to ? { from, to }   : {}),
    },
  }).then((r) => r.data)
