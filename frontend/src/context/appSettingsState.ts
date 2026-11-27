import { createContext, useContext } from 'react'
import type { AppSettings } from '../api/appSettings'

/** What `useAppSettings()` returns: the settings plus a way to load them again. */
export type AppSettingsValue = AppSettings & {
  /** Loads the settings again (after an admin saved them) so module switches and the announcement apply without a reload. */
  refresh: () => Promise<void>
}

export const SETTINGS_DEFAULTS: AppSettings = {
  featureGoals: true,
  featureDebts: true,
  featureBudgets: true,
  announcementEnabled: false,
  announcementText: '',
  announcementType: 'info',
  maintenanceEnabled: false,
  maintenanceMessage: '',
  securityMinPasswordLength: 8,
  securityRequireUppercase: false,
  securityRequireNumber: false,
  securityRequire2FA: false,
}

export const AppSettingsContext = createContext<AppSettingsValue>({ ...SETTINGS_DEFAULTS, refresh: async () => {} })
export const useAppSettings = () => useContext(AppSettingsContext)
