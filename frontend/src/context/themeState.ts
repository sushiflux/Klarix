import { createContext, useContext } from 'react'
import { STORAGE_KEYS } from '../storage/keys'

// Exactly two themes. The very first start follows the operating system once (prefers-color-scheme); after that the user's own
// choice is stored and wins. The three former colour themes are mapped when an old value is found in storage.
export type Theme = 'light' | 'dark'

const STORAGE_KEY = STORAGE_KEYS.theme

function readStored(): Theme | null {
  try {
    const v = localStorage.getItem(STORAGE_KEY)
    if (v === 'light' || v === 'light-color') return 'light'
    if (v === 'dark' || v === 'dark-color' || v === 'color') return 'dark'
  } catch { /* storage refused: fall through to the OS value */ }
  return null
}

function systemTheme(): Theme {
  try {
    return window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'
  } catch {
    return 'light'
  }
}

export function applyTheme(theme: Theme) {
  document.documentElement.setAttribute('data-theme', theme)
}

export function storeTheme(theme: Theme) {
  try { localStorage.setItem(STORAGE_KEY, theme) } catch { /* in-memory only */ }
}

// Resolved once at load, before the first render (a dark user never sees a light flash). The first value (OS or migrated old id)
// is written back, so from now on the stored choice counts and the OS is not asked again.
function initial(): Theme {
  const t = readStored() ?? systemTheme()
  storeTheme(t)
  return t
}
export const INITIAL_THEME: Theme = initial()
applyTheme(INITIAL_THEME)

export const ThemeContext = createContext<{ theme: Theme; setTheme: (t: Theme) => void }>({
  theme: 'light',
  setTheme: () => {},
})

export const useTheme = () => useContext(ThemeContext)
