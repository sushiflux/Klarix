import { currentLanguage } from '../i18n'
import { sendAppearance } from './bridge'
import { resolveTokenHex } from './colors'

// The page's theme is the truth (contract 3.7): the host paints its window border and the title colour with the top bar's colours and
// stores theme and language for its loading view and native dialogs. Sent at start and whenever <html> changes theme, design or language.

function currentAppearance() {
  const root = document.documentElement
  const topbar = resolveTokenHex('--c-topbar-bg')
  const border = resolveTokenHex('--c-border')
  if (!topbar || !border) return null
  return { theme: root.getAttribute('data-theme') === 'dark' ? ('dark' as const) : ('light' as const), language: currentLanguage(), topbar, border }
}

/** Starts watching <html>; returns the stop function. Sends nothing in a browser (the bridge drops it). */
export function startAppearanceSync(): () => void {
  let frame = 0
  const send = () => {
    cancelAnimationFrame(frame)
    // One frame later: the attribute is set, the new tokens apply
    frame = requestAnimationFrame(() => {
      const a = currentAppearance()
      if (a) sendAppearance(a)
    })
  }
  send()
  const observer = new MutationObserver(send)
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme', 'data-design', 'lang'] })
  return () => { cancelAnimationFrame(frame); observer.disconnect() }
}
