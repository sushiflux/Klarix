import api from './client'

export type BankSyncStatus = 'Never' | 'Running' | 'Success' | 'Error'

// A Klarix account that is assigned to this bank connection — carries the sync state. A bank
// connection now practically always serves exactly one account (see the BankConnection comment in the
// backend); the list still exists as an array, though, to keep the API contract stable.
export interface BankConnectionAccountDto {
  id: number
  accountId?: number
  bankAccountNumber: string
  iban?: string
  bic?: string
  subAccount?: number
  lastSync?: string
  syncStatus: BankSyncStatus
  lastError?: string
  /** Stable `bank.*` code stored with `lastError` (absent for failures stored before wave 7: fall back to bank.sync_failed). */
  lastErrorCode?: string | null
  lastBankBalance?: number
  lastPendingAmount?: number
  lastUpcomingAmount?: number
  lastImportedCount?: number
  isActive: boolean
}

export interface BankConnection {
  id: number
  bankName: string
  blzCode: number
  finTsUrl: string
  createdAt: string
  bic?: string
  accounts: BankConnectionAccountDto[]
}

// iban/bic/accountName/accountColor nur beim Anlegen relevant (Iban auch beim Update, um sie
// nachträglich korrigieren zu können). Kein Discovery-Flow mehr — die IBAN kommt direkt vom
// Nutzer, das umgeht das kaputte HIUPD-Segment-Parsing mancher Banken (DKB bestätigt) komplett.
export interface BankConnectionInput {
  bankName: string
  blzCode: number
  finTsUrl: string
  username: string
  pin: string
  bic?: string
  iban?: string
  accountName?: string
  accountColor?: string
}

export const getAll = () =>
  api.get<BankConnection[]>('/bank-connections').then((r) => r.data)

export const create = (data: BankConnectionInput) =>
  api.post<BankConnection>('/bank-connections', data).then((r) => r.data)

export const update = (id: number, data: BankConnectionInput) =>
  api.put<BankConnection>(`/bank-connections/${id}`, data).then((r) => r.data)

export const remove = (id: number) =>
  api.delete(`/bank-connections/${id}`)

export const sync = (id: number) =>
  api.post<{ imported: number }>(`/bank-connections/${id}/sync`).then((r) => r.data)

export type SyncFlowStatus = 'Running' | 'TanRequired' | 'Success' | 'Error'

export interface SyncStatusResponse {
  status: SyncFlowStatus
  tanMedium?: string
  imported?: number
  error?: string
  /** Stable code of the failure (bank.unreachable, bank.timeout, ...), present with `error` since wave 6. */
  errorCode?: string
  accountIndex?: number
  accountTotal?: number
}

export const startSync = (id: number) =>
  api.post<{ syncKey: string }>(`/bank-connections/${id}/sync/start`).then((r) => r.data)

export const getSyncStatus = (id: number, key: string) =>
  api.get<SyncStatusResponse>(`/bank-connections/${id}/sync/${key}`).then((r) => r.data)

export const submitTan = (id: number, key: string, tan = '') =>
  api.post(`/bank-connections/${id}/sync/${key}/tan`, { tan })

export const cancelSync = (id: number, key: string) =>
  api.delete(`/bank-connections/${id}/sync/${key}`)
