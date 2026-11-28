/** Copies text to the clipboard. Works on plain http too (Klarix is often served without TLS): falls back to a hidden textarea. */
export async function copyText(text: string): Promise<boolean> {
  try {
    if (navigator.clipboard && window.isSecureContext) {
      await navigator.clipboard.writeText(text)
      return true
    }
  } catch {
    /* fall through to the legacy path */
  }
  try {
    const ta = document.createElement('textarea')
    ta.value = text
    ta.setAttribute('readonly', '')
    ta.style.cssText = 'position:fixed;top:0;left:0;width:1px;height:1px;opacity:0;pointer-events:none'
    // Inside an open dialog the focus trap must not see a stray element: append to the active dialog when there is one.
    const host = document.querySelector('[aria-modal="true"]') ?? document.body
    host.appendChild(ta)
    const previous = document.activeElement as HTMLElement | null
    ta.select()
    const ok = document.execCommand('copy')
    ta.remove()
    previous?.focus?.()
    return ok
  } catch {
    return false
  }
}
