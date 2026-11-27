import { useEffect, useRef, type RefObject } from 'react'

// Shared behaviour of every dialog: only the topmost one reacts to Esc, Tab stays inside, the focus goes in on open and back on close.

const stack: symbol[] = []

const FOCUSABLE = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(',')

const visible = (el: HTMLElement) => !el.hidden && el.getClientRects().length > 0

export function focusableIn(root: HTMLElement): HTMLElement[] {
  return Array.from(root.querySelectorAll<HTMLElement>(FOCUSABLE)).filter(visible)
}

interface Options {
  /** Called on Esc (only while this dialog is the topmost one). */
  onClose?: () => void
  /** Element that gets the focus first; default: the first focusable element, or the dialog itself. */
  initialFocus?: () => HTMLElement | null | undefined
  active?: boolean
}

export function useDialogBehavior(ref: RefObject<HTMLElement | null>, { onClose, initialFocus, active = true }: Options = {}) {
  const closeRef = useRef(onClose)
  const focusRef = useRef(initialFocus)
  useEffect(() => {
    closeRef.current = onClose
    focusRef.current = initialFocus
  })

  useEffect(() => {
    const root = ref.current
    if (!active || !root) return
    const id = Symbol('dialog')
    stack.push(id)
    const previous = document.activeElement instanceof HTMLElement ? document.activeElement : null

    const target = focusRef.current?.() ?? focusableIn(root)[0] ?? root
    if (target === root && !root.hasAttribute('tabindex')) root.setAttribute('tabindex', '-1')
    target.focus({ preventScroll: true })

    const onKey = (e: KeyboardEvent) => {
      if (stack[stack.length - 1] !== id) return
      if (e.key === 'Escape') {
        e.stopPropagation()
        e.preventDefault()
        closeRef.current?.()
        return
      }
      if (e.key !== 'Tab') return
      const items = focusableIn(root)
      if (items.length === 0) {
        e.preventDefault()
        root.focus()
        return
      }
      const first = items[0]
      const last = items[items.length - 1]
      const current = document.activeElement
      if (!root.contains(current)) {
        e.preventDefault()
        first.focus()
      } else if (e.shiftKey && (current === first || current === root)) {
        e.preventDefault()
        last.focus()
      } else if (!e.shiftKey && current === last) {
        e.preventDefault()
        first.focus()
      }
    }
    document.addEventListener('keydown', onKey, true)

    return () => {
      document.removeEventListener('keydown', onKey, true)
      const i = stack.indexOf(id)
      if (i >= 0) stack.splice(i, 1)
      if (previous && document.contains(previous)) previous.focus({ preventScroll: true })
    }
  }, [ref, active])
}
