import client from './client'

export type AnnouncementType = 'info' | 'warning' | 'error'
export type UpdateChannelSetting = 'auto' | 'release' | 'beta' | 'nightly'

// Administrators get everything. Everybody else only gets the module switches, the announcement and the maintenance fields
// (backend-api.md section 13); the optional fields are missing for them.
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
  updateCheckEnabled?: boolean
  updateChannel?: UpdateChannelSetting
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
