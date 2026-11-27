import client from './client'

export type Lender = { id: number; name: string; icon: string; color: string }

export const getAll = () => client.get<Lender[]>('/lenders').then(r => r.data)
export const create = (name: string, icon: string, color: string) => client.post<Lender>('/lenders', { name, icon, color }).then(r => r.data)
export const update = (id: number, name: string, icon: string, color: string) => client.put<Lender>(`/lenders/${id}`, { name, icon, color }).then(r => r.data)
export const remove = (id: number) => client.delete(`/lenders/${id}`)
