// When do the automatic hints of a screen start? Pure decision logic (no DOM), so the timing is unit-testable.
// The page is watched with a MutationObserver; every change re-runs `decideHintStart`. No fixed polling, no give-up timeout.

/** The DOM counts as settled after this long without a change (controls of one screen usually render in one commit). */
export const QUIET_MS = 150
/** Upper bound between the first control showing up and the start, so a page that never stops changing still gets its hints. */
export const MAX_WAIT_MS = 600
/** Upper bound while a loading spinner is on the page (the controls that depend on the data are not there yet). */
export const MAX_WAIT_LOADING_MS = 2500

export interface HintStartInput {
  /** Number of the screen's controls that are on the page right now. */
  found: number
  /** Number of controls the screen would like to point at. */
  total: number
  /** A loading indicator is on the page, so more controls are probably coming. */
  loading: boolean
  /** Timestamps in ms (same clock as `now`): first time a control was seen, last DOM change. */
  firstFoundAt: number | null
  lastChangeAt: number
  now: number
}

export type HintStartDecision =
  | { action: 'idle' }                      // no control yet: wait for the next DOM change
  | { action: 'start' }
  | { action: 'wait'; ms: number }          // re-check after this long if nothing changes before

export function decideHintStart(i: HintStartInput): HintStartDecision {
  if (i.found <= 0 || i.firstFoundAt === null) return { action: 'idle' }
  // Everything is there: start right away (a spinner elsewhere on the page does not matter)
  if (i.found >= i.total) return { action: 'start' }
  const limit = i.firstFoundAt + (i.loading ? MAX_WAIT_LOADING_MS : MAX_WAIT_MS)
  if (i.now >= limit) return { action: 'start' }
  const quietFor = i.now - i.lastChangeAt
  if (!i.loading && quietFor >= QUIET_MS) return { action: 'start' }
  const untilQuiet = i.loading ? Infinity : QUIET_MS - quietFor
  return { action: 'wait', ms: Math.max(Math.min(untilQuiet, limit - i.now), 1) }
}
