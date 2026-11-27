import client from './client'

export type Threshold = { metric: string; warn: number; crit: number; alias?: string }

export const getAll  = () => client.get<Threshold[]>('/thresholds').then(r => r.data)
export const upsert  = (metric: string, warn: number, crit: number, alias?: string) =>
  client.put<Threshold>(`/thresholds/${encodeURIComponent(metric)}`, { warn, crit, alias }).then(r => r.data)
