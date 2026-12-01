// Focus guard of the visible browser mode, test side: reads what the guard process (scripts/visible/desktop.ps1, action agent) saw. Reading is all it
// does; nothing here looks at, moves or activates a window. In headless mode (no guard) every call does nothing.
import { VISIBLE } from '../scripts/config.ts'
import { GUARD_STATE_FILE, readGuard } from '../scripts/visible/visible.ts'

/** The guard writes about every 200 ms; a state older than this means the guard is gone, and then nobody watches the focus. */
const MAX_AGE_MS = 5_000

/**
 * Throws when the foreground window changed because of the run (a window of the browser or the stack came to the front) or when the guard no
 * longer reports. The runner (scripts/run.ts) ends the whole run on the same signal; this makes the test that was running fail with the reason.
 */
export function assertFocusUntouched(when: string): void {
  if (!VISIBLE) return
  const state = readGuard()
  if (!state) throw new Error(`Focus guard ${when}: no state in ${GUARD_STATE_FILE}; the foreground is not being watched, so the visible run is not safe.`)
  const age = Date.now() - state.heartbeat
  if (age > MAX_AGE_MS) throw new Error(`Focus guard ${when}: the guard has not reported for ${Math.round(age / 1000)} s; the foreground is not being watched.`)
  if (state.unsafeFrames > 0) throw new Error(`Focus guard ${when}: ${state.unsafeFrames} browser window(s) can be activated or have a taskbar button.`)
  if (state.violation || state.ownChanges > 0) {
    throw new Error(`Focus guard ${when}: the foreground window changed because of the test run (${state.violation ?? `${state.ownChanges} change(s)`}).`)
  }
}
