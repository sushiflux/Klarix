import { createContext, useContext } from 'react'
import { STORAGE_KEYS } from '../storage/keys'

export const DEV_MODE_KEY = STORAGE_KEYS.devMockActive

export interface DevModeContextType {
  isMockActive: boolean
  toggle: () => void
}

export const DevModeContext = createContext<DevModeContextType | undefined>(undefined)

export function useDevMode(): DevModeContextType {
  const ctx = useContext(DevModeContext)
  // Safe fallback when not wrapped in the provider (e.g. in production builds that omit it)
  return ctx ?? { isMockActive: false, toggle: () => {} }
}
