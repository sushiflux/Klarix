import { useState, type ReactNode } from 'react'
import { DEV_MODE_KEY, DevModeContext } from './devModeState'

export function DevModeProvider({ children }: { children: ReactNode }) {
  const [active, setActive] = useState(() => {
    try { return localStorage.getItem(DEV_MODE_KEY) === 'true' } catch { return false }
  })

  const toggle = () => {
    const next = !active
    setActive(next)
    try { localStorage.setItem(DEV_MODE_KEY, next ? 'true' : 'false') } catch { /* storage refused */ }
  }

  return <DevModeContext.Provider value={{ isMockActive: active, toggle }}>{children}</DevModeContext.Provider>
}
