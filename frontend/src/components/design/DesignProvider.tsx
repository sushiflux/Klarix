import { useEffect, useState, type ReactNode } from 'react'
import { DEFAULT_DESIGN, DESIGN_KEY, DesignContext, type Design } from './designContext'

function readStored(): Design {
  try {
    const v = localStorage.getItem(DESIGN_KEY)
    if (v === 'klassisch' || v === 'leicht') return v
  } catch { /* storage refused: the default applies */ }
  return DEFAULT_DESIGN
}

function apply(design: Design) {
  document.documentElement.setAttribute('data-design', design)
}

// Resolved once at load, before the first render, so the chosen look never flashes the other one
const INITIAL = readStored()
apply(INITIAL)

/** Holds the look ("klassisch" | "leicht") and keeps <html data-design> and the stored choice in sync. Independent of the theme. */
export function DesignProvider({ children }: { children: ReactNode }) {
  const [design, setDesignState] = useState<Design>(INITIAL)

  useEffect(() => { apply(design) }, [design])

  // Another tab of the same browser changed the choice
  useEffect(() => {
    const onStorage = (e: StorageEvent) => {
      if (e.key === DESIGN_KEY) setDesignState(readStored())
    }
    window.addEventListener('storage', onStorage)
    return () => window.removeEventListener('storage', onStorage)
  }, [])

  const setDesign = (next: Design) => {
    setDesignState(next)
    try { localStorage.setItem(DESIGN_KEY, next) } catch { /* in-memory only */ }
  }

  return <DesignContext.Provider value={{ design, setDesign }}>{children}</DesignContext.Provider>
}
