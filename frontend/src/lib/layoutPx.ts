import { useSyncExternalStore } from 'react'
import { TEXT_SCALE, getTextSize, subscribeTextSize } from '../context/textSizeState'

// The text size setting is a zoom on <html>. The browser then reports getBoundingClientRect(), clientX/clientY and innerWidth in
// window pixels, while CSS lengths (style.left, offsetWidth, scrollTop) count in layout pixels: window pixels divided by the zoom.
// Whoever measures something and writes the result into a style converts it here first.

export const uiScale = (): number => TEXT_SCALE[getTextSize()]

/** The window in layout pixels: the width the breakpoints ("@container app") see. */
export function layoutViewport(): { width: number; height: number } {
  const s = uiScale()
  return { width: window.innerWidth / s, height: window.innerHeight / s }
}

export interface LayoutRect { left: number; top: number; right: number; bottom: number; width: number; height: number }

/** Box of an element relative to the window, in layout pixels. */
export function layoutRect(el: Element): LayoutRect {
  const s = uiScale()
  const r = el.getBoundingClientRect()
  return { left: r.left / s, top: r.top / s, right: r.right / s, bottom: r.bottom / s, width: r.width / s, height: r.height / s }
}

function subscribeViewport(onChange: () => void) {
  window.addEventListener('resize', onChange)
  const stop = subscribeTextSize(onChange)
  return () => { window.removeEventListener('resize', onChange); stop() }
}

/** True while the layout is at most `max` pixels wide: the same question as `@container app (max-width: …)`. */
export function useLayoutAtMost(max: number): boolean {
  const read = () => layoutViewport().width <= max
  return useSyncExternalStore(subscribeViewport, read, () => false)
}
