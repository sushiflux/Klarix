import { useCallback, useId, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { layoutRect } from '../../lib/layoutPx'

// Own tooltip (no browser `title`): appears on hover and on keyboard focus, positioned with fixed coordinates so no scroll
// container or overflow clips it. The text is also exposed to assistive technology through aria-describedby.
// bottom-end: below the element, right edges aligned (the last button of a bar, so the tooltip stays inside the window)
type Side = 'right' | 'bottom' | 'top' | 'bottom-end'

interface Props {
  label: string
  side?: Side
  // Block wrapper (full width rows) instead of an inline one
  block?: boolean
  // No tooltip at all (e.g. the sidebar is expanded and the row already shows its name)
  disabled?: boolean
  children: ReactNode
}

export default function Tip({ label, side = 'bottom', block = false, disabled = false, children }: Props) {
  const ref = useRef<HTMLSpanElement>(null)
  const id = useId()
  const [pos, setPos] = useState<{ top: number; left: number } | null>(null)

  const show = useCallback(() => {
    const el = ref.current
    if (!el) return
    const r = layoutRect(el)
    if (side === 'right') setPos({ top: r.top + r.height / 2, left: r.right + 8 })
    else if (side === 'top') setPos({ top: r.top - 8, left: r.left + r.width / 2 })
    else if (side === 'bottom-end') setPos({ top: r.bottom + 8, left: r.right })
    else setPos({ top: r.bottom + 8, left: r.left + r.width / 2 })
  }, [side])
  const hide = useCallback(() => setPos(null), [])

  if (disabled) return <>{children}</>

  return (
    <span
      ref={ref}
      className={'cl-tip-wrap' + (block ? ' cl-tip-wrap--block' : '')}
      onMouseEnter={show}
      onMouseLeave={hide}
      onFocusCapture={(e) => { if ((e.target as HTMLElement).matches(':focus-visible')) show() }}
      onBlurCapture={hide}
      onKeyDown={(e) => { if (e.key === 'Escape') hide() }}
      aria-describedby={pos ? id : undefined}
    >
      {children}
      {pos && createPortal(
        <span id={id} role="tooltip" className={`cl-tip cl-tip--${side}`} style={{ top: pos.top, left: pos.left }}>{label}</span>,
        document.body,
      )}
    </span>
  )
}
