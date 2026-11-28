export const OPEN_WHATS_NEW_EVENT = 'klarix:whatsnew-open'

/** Opens the "What's new" window with the history (e.g. from the version display). Needs <WhatsNewGate /> to be mounted. */
export function openWhatsNew() {
  window.dispatchEvent(new CustomEvent(OPEN_WHATS_NEW_EVENT))
}
