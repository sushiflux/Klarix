import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useAuth } from './AuthContext'
import { getAppSettings, type AppSettings } from '../api/appSettings'
import { AppSettingsContext, SETTINGS_DEFAULTS, type AppSettingsValue } from './appSettingsState'

export function AppSettingsProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const userId = user?.userId ?? null
  // The loaded settings are tied to the user they were loaded for: after a sign-out or another sign-in the defaults apply
  // until the new answer arrives, without resetting state inside an effect.
  const [loaded, setLoaded] = useState<{ userId: number; settings: AppSettings } | null>(null)

  // First load per user (and again when the user changes). A failed background load keeps the defaults or the last known settings.
  useEffect(() => {
    if (userId === null) return
    let cancelled = false
    getAppSettings()
      .then((settings) => { if (!cancelled) setLoaded({ userId, settings }) })
      .catch(() => {})
    return () => { cancelled = true }
  }, [userId])

  // For callers: load again after an admin saved the settings, so module switches and the announcement apply without a reload
  const refresh = useCallback(async () => {
    if (userId === null) return
    try {
      setLoaded({ userId, settings: await getAppSettings() })
    } catch { /* keep the last known settings */ }
  }, [userId])

  const settings = loaded && loaded.userId === userId ? loaded.settings : SETTINGS_DEFAULTS
  const value = useMemo<AppSettingsValue>(() => ({ ...settings, refresh }), [settings, refresh])

  return <AppSettingsContext.Provider value={value}>{children}</AppSettingsContext.Provider>
}
