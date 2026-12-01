import client from './client'

export type Debt = {
  id: number
  name: string
  originalAmount: number
  remainingAmount: number
  interestRate: number
  introInterestRate: number | null
  introMonths: number | null
  monthlyPayment: number
  startDate: string
  notes: string | null
  color: string
  lenderId: number | null
  lender?: { id: number; name: string } | null
  /** The account the loan belongs to; omitted by the server when the loan has none (check with `!= null`). */
  accountId?: number
  createdAt: string
}

/** `accountId: null` means "no account" (a foreign or unknown id is refused by the server with `fields.accountId`). */
export type DebtInput = Omit<Debt, 'id' | 'createdAt' | 'lender' | 'accountId'> & { accountId: number | null }

/**
 * `accountId` returns the loans of that account plus the loans without an account; without it (or null = "all accounts") every loan.
 */
export const getAll = (accountId?: number | null) =>
  client.get<Debt[]>('/debts', { params: accountId != null ? { accountId } : undefined }).then(r => r.data)
export const create = (d: DebtInput)              => client.post<Debt>('/debts', d).then(r => r.data)
export const update = (id: number, d: DebtInput)  => client.put<Debt>(`/debts/${id}`, d).then(r => r.data)
export const remove = (id: number)                => client.delete(`/debts/${id}`)
export const pay    = (id: number, amount: number, isSonderzahlung: boolean) =>
  client.post<Debt>(`/debts/${id}/pay`, { amount, isSonderzahlung }).then(r => r.data)
