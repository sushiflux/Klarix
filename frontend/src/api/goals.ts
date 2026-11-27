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
  createdAt: string
}

export type GoalInput = Omit<Goal, 'id' | 'createdAt'>

export const getAll  = ()                           => client.get<Goal[]>('/goals').then(r => r.data)
export const create  = (d: GoalInput)               => client.post<Goal>('/goals', d).then(r => r.data)
export const update  = (id: number, d: GoalInput)   => client.put<Goal>(`/goals/${id}`, d).then(r => r.data)
export const remove  = (id: number)                 => client.delete(`/goals/${id}`)
export const deposit = (id: number, amount: number) => client.post<Goal>(`/goals/${id}/deposit`, { amount }).then(r => r.data)
