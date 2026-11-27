import client from './client'

export type PaymentMethod = { id: number; name: string; icon: string; color: string }

export const getAll = () => client.get<PaymentMethod[]>('/payment-methods').then(r => r.data)
export const create = (name: string, icon: string, color: string) => client.post<PaymentMethod>('/payment-methods', { name, icon, color }).then(r => r.data)
export const update = (id: number, name: string, icon: string, color: string) => client.put<PaymentMethod>(`/payment-methods/${id}`, { name, icon, color }).then(r => r.data)
export const remove = (id: number) => client.delete(`/payment-methods/${id}`)
