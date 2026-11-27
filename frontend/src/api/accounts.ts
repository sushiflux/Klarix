import api from './client'

export type AccountType = 'Girokonto' | 'Tagesgeld' | 'Depot'

export interface Account {
  id: number
  userId: number
  name: string
  type: AccountType
  color: string
  isDefault: boolean
  currentBalance?: number
}

export interface AccountSummary {
  account: Account
  balance: number
  bankBalance?: number
  bankBalanceAt?: string
  // Signierter Netto-Betrag ALLER von der Bank gemeldeten vorgemerkten/anstehenden Positionen
  // (fließt in den angezeigten Kontostand ein, siehe Dashboard.tsx). upcomingAmount schlüsselt
  // davon separat den Anteil mit Buchungsdatum in der Zukunft auf (z.B. eine bereits angekündigte,
  // aber noch nicht fällige Lastschrift) — rein informativ, keine eigene Summe.
  pendingAmount?: number
  upcomingAmount?: number
  isBankLinked: boolean
}

export type AccountInput = Omit<Account, 'id' | 'userId'>

export const getAll = () =>
  api.get<AccountSummary[]>('/accounts').then((r) => r.data)

export const create = (a: AccountInput) =>
  api.post<Account>('/accounts', a).then((r) => r.data)

export const update = (id: number, a: AccountInput) =>
  api.put<Account>(`/accounts/${id}`, a).then((r) => r.data)

export const remove = (id: number) =>
  api.delete(`/accounts/${id}`)

export const updateBalance = (id: number, balance: number) =>
  api.patch(`/accounts/${id}/balance`, { balance })
