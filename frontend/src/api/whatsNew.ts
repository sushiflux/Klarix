import api from './client'

export type WhatsNewCategory = 'new' | 'change' | 'fix' | 'security' | 'removed' | 'deprecated'

export interface WhatsNewLine { category: WhatsNewCategory; emoji: string; text: string; maintenance: boolean }
export interface WhatsNewArea { name: string; isGeneral: boolean; lines: WhatsNewLine[] }
export interface WhatsNewContent { areas: WhatsNewArea[]; adminAreas?: WhatsNewArea[] }
export interface WhatsNewEntry {
  version: string
  display: string
  channel: string
  platforms?: string
  content: { en: WhatsNewContent; de: WhatsNewContent }
}
export interface WhatsNewResponse {
  currentVersion: string
  display: string
  channel: string
  lastSeenVersion?: string
  autoOpen: boolean
  entries: WhatsNewEntry[]
}

export const getWhatsNew = () => api.get<WhatsNewResponse>('/whats-new').then((r) => r.data)
export const getWhatsNewHistory = (limit = 20) =>
  api.get<WhatsNewResponse>('/whats-new/history', { params: { limit } }).then((r) => r.data)
export const markWhatsNewSeen = () => api.post('/whats-new/seen')
