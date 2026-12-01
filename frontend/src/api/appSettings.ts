import client from './client'
import type { UpdateCheckFrequency } from './updates'

export type AnnouncementType = 'info' | 'warning' | 'error'

// Administrators get everything. Everybody else only gets the module switches, the announcement and the maintenance fields
// the optional fields are missing for them.
export interface AppSettings {
  featureGoals: boolean
  featureDebts: boolean
  featureBudgets: boolean
  announcementEnabled: boolean
  announcementText: string
  announcementType: string
  maintenanceEnabled?: boolean
  maintenanceMessage?: string
  securityMinPasswordLength: number
  securityRequireUppercase: boolean
  securityRequireNumber: boolean
  securityRequire2FA: boolean
  /** How the server looks for new versions by itself; a manual check always works. The update channel is no setting: the installation fixes it. */
  updateCheckFrequency?: UpdateCheckFrequency
}

export interface PublicSettings {
  announcementEnabled: boolean
  announcementText: string
  announcementType: string
  maintenanceEnabled?: boolean
  maintenanceMessage?: string
}

export const getAppSettings    = () => client.get<AppSettings>('/app-settings').then(r => r.data)
// Admin + step-up on the server; the api client adds the X-Klarix-StepUp header, callers wrap this in useStepUp().run()
export const saveAppSettings   = (dto: AppSettings) => client.put('/app-settings', dto)
export const getPublicSettings = () => client.get<PublicSettings>('/app-settings/public').then(r => r.data)
export const flushCache        = () => client.post('/app-settings/flush-cache')
