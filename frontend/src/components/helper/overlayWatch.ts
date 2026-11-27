import { useSyncExternalStore } from 'react'

// The helper waits while something else owns the screen: one of our dialogs (confirm, step-up, "What's new", forms in the shared
// Modal), a full-page status layer, or the navigation drawer. The helper's own elements carry data-helper and never count.
const OVERLAY_SELECTOR = [
  '.cl-modal-overlay',
  '.cl-dialog-overlay',
  '.cl-status-overlay',
  '.cl-sidebar--drawer.open',
  '[role="dialog"][aria-modal="true"]:not([data-helper])',
  '[role="alertdialog"]:not([data-helper])',
].join(',')

export function otherOverlayOpen(): boolean {
  return document.querySelector(OVERLAY_SELECTOR) !== null
}

function subscribe(onChange: () => void) {
  // Dialogs are added and removed from the DOM; the drawer only changes a class, so a slow poll covers that case.
  let frame = 0
  const schedule = () => {
    if (frame) return
    frame = requestAnimationFrame(() => {
      frame = 0
      onChange()
    })
  }
  const observer = new MutationObserver(schedule)
  observer.observe(document.body, { childList: true, subtree: true })
  const timer = window.setInterval(onChange, 400)
  return () => {
    observer.disconnect()
    window.clearInterval(timer)
    if (frame) cancelAnimationFrame(frame)
  }
}

/** True while any other overlay is on the screen. */
export function useOtherOverlayOpen(): boolean {
  return useSyncExternalStore(subscribe, otherOverlayOpen, () => false)
}
