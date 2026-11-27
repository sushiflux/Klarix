import client from './client'

export interface ActivityLogEntry {
  id: number
  userId: number | null
  username: string
  action: string
  category: string
  occurredAt: string
  // New columns (backend-api.md section 14); omitted when empty
  targetUserId?: number
  targetName?: string
  detail?: string
  ipAddress?: string
}

export interface ActivityLogPage {
  items: ActivityLogEntry[]
  total: number
  page: number
  pageSize: number
}

export async function getActivityLog(params: {
  page?: number
  pageSize?: number
  category?: string
  action?: string
  userId?: number
}): Promise<ActivityLogPage> {
  const { data } = await client.get('/activity-log', { params })
  return data
}

export async function getActivityLogActions(category?: string): Promise<string[]> {
  const { data } = await client.get('/activity-log/actions', { params: { category } })
  return data
}
