import type { ReactNode } from 'react'

interface Props {
  /** The longest texts this slot can show; invisible copies take their room so the layout never moves. */
  reserve?: string[]
  /** Minimum number of text lines to keep free (default 2). */
  lines?: number
  children?: ReactNode
  className?: string
  id?: string
}

/**
 * Message slot with reserved room. The visible message and the invisible candidates share one grid cell, so the slot is always as
 * tall as the longest candidate at the current width (wrapping included) and a message appearing or disappearing moves nothing.
 */
export default function ReservedMessage({ reserve = [], lines = 2, children, className = '', id }: Props) {
  return (
    <div className={`cl-reserved ${className}`.trim()} style={{ ['--cl-reserved-lines' as string]: lines }}>
      <div className="cl-reserved-live" id={id} aria-live="polite">{children}</div>
      {reserve.map((text, i) => (
        <div key={i} className="cl-reserved-ghost" aria-hidden>{text}</div>
      ))}
    </div>
  )
}
