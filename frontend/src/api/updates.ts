import api from './client'

export interface UpdateLatest {
  tag: string
  version: string
  display: string
  channel: string
  publishedAt?: string
  url?: string
  notes?: string
}

export interface UpdateStatus {
  status: 'disabled' | 'never' | 'up_to_date' | 'update_available' | 'error'
  disabledReason?: 'dev' | 'switched_off'
  currentVersion: string
  currentDisplay: string
  currentChannel: string
  checkChannel?: string
  checkedAt?: string
  updateAvailable: boolean
  latest?: UpdateLatest
  error?: { code: string; message: string; errorId?: string; details?: string }
  platform?: 'docker' | 'unraid' | 'windows' | 'other'
  /** Image of the container (docker and unraid) and the tag of the checked channel (nightly, beta or latest); absent with an older backend. */
  image?: string
  imageTag?: 'nightly' | 'beta' | 'latest'
  /** Update command, only for docker (null for unraid). */
  command?: string | null
}

export const getUpdateStatus = () => api.get<UpdateStatus>('/updates').then((r) => r.data)
export const checkForUpdates = () => api.post<UpdateStatus>('/updates/check').then((r) => r.data)
