import api from './client'
import type { Account } from './accounts'

export interface Category {
  id: number
  name: string
  color: string
  icon: string
  isDefault: boolean
  parentCategoryId?: number | null
  parentCategory?: { id: number; name: string; color: string }
}

export interface Transaction {
  id: number
  userId: number
  amount: number
  description: string
  date: string
  categoryId: number | null
  accountId: number | null
  debtId: number | null
  type: 'Income' | 'Expense'
  notes: string
  isBankSynced: boolean
  isPending: boolean
  category?: Category
  account?: Account
  suggestedCategoryId?: number
  suggestedCategoryName?: string
  suggestedCategoryColor?: string
  // SEPA-Referenzfelder aus dem Bank-Sync (nicht jede Bank/Buchung füllt alle) — nur zur Anzeige
  // im Transaktions-Detail-Popup, siehe TransactionDetailModal in Transactions.tsx.
  recipientIban?: string
  recipientBic?: string
  mandateReference?: string
  creditorId?: string
  endToEndReference?: string
  customerReference?: string
}

export type TransactionInput = Omit<Transaction, 'id' | 'userId' | 'category' | 'account' | 'isBankSynced' | 'isPending'>

export const getAll = () =>
  api.get<Transaction[]>('/transactions').then((r) => r.data)

export const getByType = (
  type: 'Income' | 'Expense', accountId?: number, months?: number, from?: string, to?: string,
) =>
  api.get<Transaction[]>('/transactions/by-type', {
    params: {
      type,
      ...(accountId ? { accountId } : {}),
      ...(months    ? { months }    : {}),
      ...(from && to ? { from, to } : {}),
    },
  }).then((r) => r.data)

export const update = (id: number, tx: TransactionInput) =>
  api.put<Transaction>(`/transactions/${id}`, tx).then((r) => r.data)

export const remove = (id: number) =>
  api.delete(`/transactions/${id}`)

export const bulkDelete = (ids: number[]) =>
  api.delete<{ deleted: number }>('/transactions/bulk', { data: { ids } }).then((r) => r.data)

export const bulkUpdateCategory = (ids: number[], categoryId: number | null) =>
  api.patch<{ updated: number }>('/transactions/bulk-category', { ids, categoryId }).then((r) => r.data)

export const deleteAll = () =>
  api.delete<{ deleted: number }>('/transactions/all').then((r) => r.data)
