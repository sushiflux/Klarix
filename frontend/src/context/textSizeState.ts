import { useSyncExternalStore } from 'react'
import { STORAGE_KEYS } from '../storage/keys'

// Text size of the whole interface: a personal setting of this browser (device), on top of the display scaling of the operating system,
// which already reaches the page by itself. Written to <html data-text-size="...">; the stylesheet turns it into one zoom on the root
// (styles/tokens.css and base.css). Same pattern as the theme: stored value, checked, with an in-memory fallback.
export type TextSize = 'normal' | 'large' | 'xlarge' | 'huge'
export const TEXT_SIZES: readonly TextSize[] = ['normal', 'large', 'xlarge', 'huge']
export const DEFAULT_TEXT_SIZE: TextSize = 'normal'

/** Factor of each step. Keep in sync with --ui-scale in styles/tokens.css. */
export const TEXT_SCALE: Record<TextSize, number> = { normal: 1, large: 1.15, xlarge: 1.3, huge: 1.5 }

const KEY = STORAGE_KEYS.textSize

/** Anything that is not one of the four steps counts as "normal". */
export function toTextSize(value: unknown): TextSize {
  return TEXT_SIZES.includes(value as TextSize) ? (value as TextSize) : DEFAULT_TEXT_SIZE
}

function readStored(): TextSize {
  try { return toTextSize(localStorage.getItem(KEY)) } catch { return DEFAULT_TEXT_SIZE }
}

function apply(size: TextSize) {
  document.documentElement.setAttribute('data-text-size', size)
}

// Resolved once at load, before the first render (main.tsx imports this module first), so nothing jumps and the sign-in, status and
// crash pages follow it too: they only need the attribute.
let current: TextSize = readStored()
apply(current)

const listeners = new Set<() => void>()

function change(size: TextSize) {
  if (size === current) return
  current = size
  apply(size)
  listeners.forEach((l) => l())
}

export function setTextSize(size: TextSize) {
  const next = toTextSize(size)
  try { localStorage.setItem(KEY, next) } catch { /* in-memory only */ }
  change(next)
}

export const getTextSize = (): TextSize => current

export function subscribeTextSize(listener: () => void): () => void {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}

// Another tab of the same browser changed the choice
window.addEventListener('storage', (e) => { if (e.key === KEY) change(readStored()) })

export function useTextSize(): { textSize: TextSize; setTextSize: (size: TextSize) => void } {
  const textSize = useSyncExternalStore(subscribeTextSize, getTextSize, getTextSize)
  return { textSize, setTextSize }
}
