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
  createdAt: string
}

export type DebtInput = Omit<Debt, 'id' | 'createdAt' | 'lender'>

export const getAll = ()                          => client.get<Debt[]>('/debts').then(r => r.data)
export const create = (d: DebtInput)              => client.post<Debt>('/debts', d).then(r => r.data)
export const update = (id: number, d: DebtInput)  => client.put<Debt>(`/debts/${id}`, d).then(r => r.data)
export const remove = (id: number)                => client.delete(`/debts/${id}`)
export const pay    = (id: number, amount: number, isSonderzahlung: boolean) =>
  client.post<Debt>(`/debts/${id}/pay`, { amount, isSonderzahlung }).then(r => r.data)
