import { useSyncExternalStore } from 'react'
import type { HintStep, ScreenHints } from './types'
import { STORAGE_KEYS } from '../../storage/keys'

// State of the live helper: which screen registered hints, what the user has seen, and the running session (intro or hints).
// A tiny module-level store (no provider needed): the "?" button, the settings page and the helper itself talk to it.

export const HELPER_SEEN_KEY = STORAGE_KEYS.helperSeen

/** Number of steps of the intro tour (texts: helper:intro.s1 .. sN). */
export const INTRO_STEPS = 6

interface Seen {
  intro: boolean
  screens: string[]
}

// Remembered per browser in localStorage. When storage is refused (private mode, policy) the same data lives in memory for the tab.
let memory: Seen = { intro: false, screens: [] }

function readSeen(): Seen {
  try {
    const raw = localStorage.getItem(HELPER_SEEN_KEY)
    if (raw) {
      const parsed = JSON.parse(raw) as Partial<Seen>
      memory = {
        intro: parsed.intro === true,
        screens: Array.isArray(parsed.screens) ? parsed.screens.filter((s): s is string => typeof s === 'string') : [],
      }
    }
  } catch {
    /* storage refused or unreadable: the in-memory copy is used */
  }
  return memory
}

function writeSeen(next: Seen) {
  memory = next
  try {
    localStorage.setItem(HELPER_SEEN_KEY, JSON.stringify(next))
  } catch {
    /* in-memory only */
  }
}

export type HelperSession =
  | { kind: 'intro'; index: number }
  | { kind: 'hints'; screen: string; steps: HintStep[]; index: number; manual: boolean }

interface HelperState {
  /** Hints of the screen that is on display right now (null on screens without hints). */
  screen: ScreenHints | null
  session: HelperSession | null
  introSeen: boolean
  /** Bumps whenever the seen state changes so subscribers re-read it. */
  seenVersion: number
}

let state: HelperState = { screen: null, session: null, introSeen: readSeen().intro, seenVersion: 0 }
const listeners = new Set<() => void>()

function set(patch: Partial<HelperState>) {
  state = { ...state, ...patch }
  listeners.forEach((l) => l())
}

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

export function useHelperState(): HelperState {
  return useSyncExternalStore(subscribe, () => state, () => state)
}

export function isScreenSeen(screen: string): boolean {
  return readSeen().screens.includes(screen)
}

function markScreenSeen(screen: string) {
  const seen = readSeen()
  if (seen.screens.includes(screen)) return
  writeSeen({ ...seen, screens: [...seen.screens, screen] })
  set({ seenVersion: state.seenVersion + 1 })
}

// ── Targets ─────────────────────────────────────────────────────────────────────────────────────────────────────────

const escape = (value: string) => (typeof CSS !== 'undefined' && CSS.escape ? CSS.escape(value) : value.replace(/["\\]/g, '\\$&'))

/** First control marked with data-hint="target" that is really on the page: it has a size, is not inert and is not pushed off sideways. */
export function findHintTarget(target: string): HTMLElement | null {
  const nodes = document.querySelectorAll<HTMLElement>(`[data-hint="${escape(target)}"]`)
  for (const el of Array.from(nodes)) {
    if (el.closest('[inert], [hidden]')) continue
    const r = el.getBoundingClientRect()
    if (r.width <= 0 || r.height <= 0) continue
    if (r.right <= 0 || r.left >= window.innerWidth) continue
    if (getComputedStyle(el).visibility === 'hidden') continue
    return el
  }
  return null
}

/** The steps of a screen whose control exists right now (a control that is not on the page is skipped, never pointed at). */
export function availableSteps(hints: ScreenHints): HintStep[] {
  return hints.steps.filter((s) => findHintTarget(s.target) !== null)
}

// ── Screen registration (useScreenHints) ───────────────────────────────────────────────────────────────────────────

export function registerScreen(hints: ScreenHints): () => void {
  set({ screen: hints })
  return () => {
    // Only clear when it is still this screen (the next screen may already have registered itself)
    if (state.screen === hints) {
      const running = state.session
      set({ screen: null, session: running && running.kind === 'hints' && running.screen === hints.screen ? null : running })
    }
  }
}

// ── Sessions ────────────────────────────────────────────────────────────────────────────────────────────────────────

export function startIntro() {
  set({ session: { kind: 'intro', index: 0 } })
}

/**
 * Starts the hints of the registered screen. Steps whose control is not on the page are left out. With no step at all the
 * session still opens (one calm card) when the user asked for it with "?", but not for the automatic start.
 */
export function startHints(options: { manual: boolean }): boolean {
  const hints = state.screen
  if (!hints) return false
  const steps = availableSteps(hints)
  if (steps.length === 0) {
    if (!options.manual) return false
    set({
      session: {
        kind: 'hints', screen: hints.screen, index: 0, manual: true,
        steps: [{ id: '__empty', target: 'helper', titleKey: 'helper:hints.empty.title', bodyKey: 'helper:hints.empty.body' }],
      },
    })
    return true
  }
  set({ session: { kind: 'hints', screen: hints.screen, steps, index: 0, manual: options.manual } })
  return true
}

export function nextStep() {
  const s = state.session
  if (!s) return
  const total = s.kind === 'intro' ? INTRO_STEPS : s.steps.length
  if (s.index + 1 >= total) finish()
  else set({ session: { ...s, index: s.index + 1 } })
}

export function previousStep() {
  const s = state.session
  if (!s || s.index === 0) return
  set({ session: { ...s, index: s.index - 1 } })
}

/** Reached the end: the intro or the screen's hints count as seen. */
export function finish() {
  const s = state.session
  if (!s) return
  if (s.kind === 'intro') {
    writeSeen({ ...readSeen(), intro: true })
    set({ session: null, introSeen: true, seenVersion: state.seenVersion + 1 })
  } else {
    markScreenSeen(s.screen)
    set({ session: null })
  }
}

/**
 * Skip / Esc. Skipping the intro marks it seen and also the hints of the screen it was opened on, so the user is not met by a
 * second tour right after dismissing the first. Skipped hints count as seen as well (they come back through "?").
 */
export function skip() {
  const s = state.session
  if (!s) return
  if (s.kind === 'intro' && state.screen) markScreenSeen(state.screen.screen)
  finish()
}

/** Drops a running session without remembering anything (the screen changed underneath it). */
export function cancel() {
  if (state.session) set({ session: null })
}

/** "Einführung und Hinweise neu starten": forgets everything seen and shows the intro right away. */
export function restartAll() {
  writeSeen({ intro: false, screens: [] })
  set({ introSeen: false, session: { kind: 'intro', index: 0 }, seenVersion: state.seenVersion + 1 })
}

/** For tests and the demo: the plain state without React. */
export function getHelperState(): HelperState {
  return state
}
