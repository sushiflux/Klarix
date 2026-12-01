import { createContext, useContext } from 'react'
import { STORAGE_KEYS } from '../../storage/keys'

// Two looks, independent of light/dark: "klassisch" (the current look) and "leicht" (variant B, light, decision 2026-11-26).
// The choice is a personal setting of this browser, stored in localStorage and written to <html data-design="...">; the look itself
// comes from tokens (styles/tokens.css) and component overrides scoped under [data-design="leicht"] (@variant leicht in the block
// CSS, leicht: utilities in the markup).
export type Design = 'klassisch' | 'leicht'
export const DESIGNS: readonly Design[] = ['klassisch', 'leicht']
export const DESIGN_KEY = STORAGE_KEYS.design
export const DEFAULT_DESIGN: Design = 'klassisch'

// The switch offers "Leicht" only when the look really restyles the app (true since wave 4: tokens, components, charts and
// status pages, light and dark). The infrastructure (storage, attribute, provider) works independently of this flag.
export const LEICHT_AVAILABLE = true

interface DesignContextValue {
  design: Design
  setDesign: (design: Design) => void
}

export const DesignContext = createContext<DesignContextValue>({ design: DEFAULT_DESIGN, setDesign: () => {} })

export function useDesign(): DesignContextValue {
  return useContext(DesignContext)
}
