import client from './client'

export type Goal = {
  id: number
  name: string
  targetAmount: number
  currentAmount: number
  deadline: string | null
  color: string
  icon: string
  notes: string
  /** The account the goal belongs to; omitted by the server when the goal has none (check with `!= null`). */
  accountId?: number
  createdAt: string
}

/** `accountId: null` means "no account" (the server then stores none and a foreign or unknown id is refused with `fields.accountId`). */
export type GoalInput = Omit<Goal, 'id' | 'createdAt' | 'accountId'> & { accountId: number | null }

/**
 * `accountId` returns the goals of that account plus the goals without an account; without it (or null = "all accounts") every goal.
 */
export const getAll  = (accountId?: number | null) =>
  client.get<Goal[]>('/goals', { params: accountId != null ? { accountId } : undefined }).then(r => r.data)
export const create  = (d: GoalInput)               => client.post<Goal>('/goals', d).then(r => r.data)
export const update  = (id: number, d: GoalInput)   => client.put<Goal>(`/goals/${id}`, d).then(r => r.data)
export const remove  = (id: number)                 => client.delete(`/goals/${id}`)
export const deposit = (id: number, amount: number) => client.post<Goal>(`/goals/${id}/deposit`, { amount }).then(r => r.data)
