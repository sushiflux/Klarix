// Web messages between the page and the Windows program (contract 3.3). One module per side; this is the page side.
// In a browser the bridge is a no-op: `window.chrome.webview` only exists inside the program's WebView2 window, and the page sends
// only after the edition boot found `edition === "desktop"` (setBridgeEnabled). Every message is versioned JSON.

export const BRIDGE_VERSION = 1

export type WindowAction = 'window.minimize' | 'window.toggleMaximize' | 'window.close'

export interface ShellAppearance {
  theme: 'dark' | 'light'
  language: 'de' | 'en'
  /** Top bar colour as #RRGGBB (the host paints the window border and the DWM caption with it). */
  topbar: string
  /** Border colour as #RRGGBB. */
  border: string
}

export type OutgoingMessage =
  | { v: 1; type: 'shell.ready' }
  | { v: 1; type: WindowAction }
  | ({ v: 1; type: 'shell.appearance' } & ShellAppearance)

export interface WindowState {
  maximized: boolean
  active: boolean
}

interface WebViewHost {
  postMessage: (message: unknown) => void
  addEventListener: (type: 'message', listener: (event: { data: unknown }) => void) => void
  removeEventListener: (type: 'message', listener: (event: { data: unknown }) => void) => void
}

const HEX = /^#[0-9A-Fa-f]{6}$/

let enabled = false

/** The WebView2 host object of the program window, or null (browser, tests). */
function host(): WebViewHost | null {
  const w = (globalThis as { chrome?: { webview?: WebViewHost } }).chrome?.webview
  return w && typeof w.postMessage === 'function' ? w : null
}

/** True inside the program's window (the host object exists). Says nothing about the edition: that comes from GET /api/version. */
export const isHostAvailable = (): boolean => host() !== null

/** Switched on by the edition boot when the server reports `edition === "desktop"`. Off: every send is dropped. */
export function setBridgeEnabled(on: boolean): void {
  enabled = on
}
export const isBridgeEnabled = (): boolean => enabled && host() !== null

/** Sends one message; false when nothing was sent (browser, edition server, colours that the host would drop). */
export function postToHost(message: OutgoingMessage): boolean {
  const h = host()
  if (!enabled || !h) return false
  if (message.type === 'shell.appearance' && !(HEX.test(message.topbar) && HEX.test(message.border))) return false
  h.postMessage(message)
  return true
}

export const sendReady = (): boolean => postToHost({ v: BRIDGE_VERSION, type: 'shell.ready' })
export const minimizeWindow = (): boolean => postToHost({ v: BRIDGE_VERSION, type: 'window.minimize' })
export const toggleMaximizeWindow = (): boolean => postToHost({ v: BRIDGE_VERSION, type: 'window.toggleMaximize' })
export const closeWindow = (): boolean => postToHost({ v: BRIDGE_VERSION, type: 'window.close' })
export const sendAppearance = (appearance: ShellAppearance): boolean => postToHost({ v: BRIDGE_VERSION, type: 'shell.appearance', ...appearance })

/** Reads what the host sent: the host may post an object (JSON) or a string. Anything but a valid `window.state` v1 is dropped (null). */
export function parseHostMessage(data: unknown): WindowState | null {
  let value = data
  if (typeof value === 'string') {
    try { value = JSON.parse(value) as unknown } catch { return null }
  }
  if (typeof value !== 'object' || value === null) return null
  const m = value as Record<string, unknown>
  if (m.v !== BRIDGE_VERSION || m.type !== 'window.state') return null
  if (typeof m.maximized !== 'boolean' || typeof m.active !== 'boolean') return null
  return { maximized: m.maximized, active: m.active }
}

/** Listens for `window.state`; returns the unsubscribe function. A no-op without the host object. */
export function onWindowState(listener: (state: WindowState) => void): () => void {
  const h = host()
  if (!h) return () => {}
  const handler = (event: { data: unknown }) => {
    const state = parseHostMessage(event.data)
    if (state) listener(state)
  }
  h.addEventListener('message', handler)
  return () => h.removeEventListener('message', handler)
}
