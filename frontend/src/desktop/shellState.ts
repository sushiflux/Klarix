import { useSyncExternalStore } from 'react'
import { onWindowState, setBridgeEnabled, type WindowState } from './bridge'

// The page's knowledge about the program window: whether it runs in the program at all (set once by the edition boot) and the window
// state the host posts (maximised, active). Both live outside React so the crash page and the full-page status layers, which sit outside
// the providers, can read them too.

type Listener = () => void
const listeners = new Set<Listener>()
const emit = () => listeners.forEach((l) => l())
const subscribe = (l: Listener) => { listeners.add(l); return () => { listeners.delete(l) } }

let desktop = false
let windowState: WindowState = { maximized: false, active: true }

type AttributeTarget = Pick<HTMLElement, 'setAttribute' | 'removeAttribute'>

/** Writes the state to the element the CSS reads: data-shell, data-window-maximized, data-window-active. */
export function applyShellAttributes(el: AttributeTarget, isDesktop: boolean, state: WindowState): void {
  if (!isDesktop) {
    el.removeAttribute('data-shell')
    el.removeAttribute('data-window-maximized')
    el.removeAttribute('data-window-active')
    return
  }
  el.setAttribute('data-shell', 'desktop')
  el.setAttribute('data-window-maximized', String(state.maximized))
  el.setAttribute('data-window-active', String(state.active))
}

const apply = () => { if (typeof document !== 'undefined') applyShellAttributes(document.documentElement, desktop, windowState) }

/** The edition boot found the Windows program (or left it again). Also switches the bridge on and off. */
export function setDesktopShell(on: boolean): void {
  if (desktop === on) return
  desktop = on
  setBridgeEnabled(on)
  apply()
  emit()
}

export function setWindowState(next: WindowState): void {
  if (next.maximized === windowState.maximized && next.active === windowState.active) return
  windowState = next
  apply()
  emit()
}

/** Listens to the host's `window.state` messages for as long as the page lives in the program. Returns the unsubscribe function. */
export const startWindowStateSync = (): (() => void) => onWindowState(setWindowState)

export const isDesktopShell = (): boolean => desktop
export const getWindowState = (): WindowState => windowState
export const useDesktopShell = (): boolean => useSyncExternalStore(subscribe, () => desktop, () => false)
export const useWindowState = (): WindowState => useSyncExternalStore(subscribe, () => windowState, () => windowState)

/** Test helper: back to the browser state. */
export function resetShellState(): void {
  desktop = false
  windowState = { maximized: false, active: true }
  setBridgeEnabled(false)
  emit()
}
