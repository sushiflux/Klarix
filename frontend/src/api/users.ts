import client from './client'

export interface UserItem {
  id: number
  username: string
  displayName: string
  email: string
  role: string
  createdAt: string
  lastLoginAt: string | null
  mustChangePassword: boolean
  countdownEnabled: boolean
  countdownItemsJson: string | null
}

export interface CreateUserData {
  username: string
  password: string
  displayName: string
  email: string
  role: string
  mustChangePassword: boolean
}

export interface UpdateUserData {
  displayName: string
  email: string
  role: string
  mustChangePassword: boolean
  countdownEnabled: boolean
  countdownItemsJson: string | null
}

export const ROLES = ['Benutzer', 'Administrator'] as const
export type Role = typeof ROLES[number]

export const ASSIGNABLE_ROLES: readonly string[] = ROLES

export const getUsers       = ()                                    => client.get<UserItem[]>('/users').then(r => r.data)
export const createUser     = (d: CreateUserData)                   => client.post<UserItem>('/users', d).then(r => r.data)
export const updateUser     = (id: number, d: UpdateUserData)       => client.put<UserItem>(`/users/${id}`, d).then(r => r.data)
export const resetPassword  = (id: number, newPassword: string)     => client.put(`/users/${id}/password`, { newPassword })
export const deleteUser     = (id: number)                          => client.delete(`/users/${id}`)
