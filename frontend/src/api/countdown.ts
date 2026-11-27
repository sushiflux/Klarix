import client from './client'

export interface CountdownItem {
  date: string
  time: string
  title: string
  note: string
}

export interface CountdownConfig {
  enabled: boolean
  itemsJson: string | null
}

export const getCountdown = () =>
  client.get<CountdownConfig>('/countdown').then(r => r.data)

export function parseItems(json: string | null): CountdownItem[] {
  if (!json) return []
  try { return JSON.parse(json) } catch { return [] }
}
