import { useEffect } from 'react'
import type { ScreenHints } from './types'
import { registerScreen } from './helperStore'

/**
 * Registers the hints of the current main screen. The live helper shows them once on the first visit and again whenever the
 * user presses the "?" button in the top bar. Pass a module-level constant so the reference stays stable between renders.
 */
export function useScreenHints(hints: ScreenHints): void {
  useEffect(() => registerScreen(hints), [hints])
}
