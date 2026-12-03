import { Check } from 'lucide-react'
import type { UpdateMark as Mark } from './updateState'

const RADIUS = 13
const CIRCUMFERENCE = 2 * Math.PI * RADIUS

interface Props {
  mark: Mark
  /** 0..100 for the ring that fills while installing. */
  progress?: number | null
  /**
   * 'icon': laid over the top right of a 48 px button (absolute); 'inline': a small static dot or triangle for a menu entry or badge.
   * The mark never changes the size of the button it sits on.
   */
  placement?: 'icon' | 'inline'
  /** On the phone's menu button only the dot or the triangle is repeated, never the ring. */
  variant?: 'full' | 'menu'
}

/**
 * The small mark at the top right of the info icon: a filled dot (update available), a thin ring that fills with the progress plus the dot
 * (installing, downloading), a turning ring plus the dot (restarting; static with reduced motion), a closed ring plus the dot (verifying),
 * a closed ring with a check (ready), an empty ring (scheduled for the exit), a warning triangle (failed). Decorative: the state is
 * carried by the tooltip and the aria-label of the button, never by the mark alone.
 */
export default function UpdateMark({ mark, progress = 0, placement = 'icon', variant = 'full' }: Props) {
  if (mark === 'plain') return null
  const cls = `cl-update-mark cl-update-mark--${placement}`
  if (mark === 'warn') {
    return (
      <svg className={`${cls} cl-update-mark-warn`} viewBox="0 0 18 18" aria-hidden="true" data-mark="warn">
        <path className="cl-update-mark-tri" d="M9 1.8 L16.6 15.2 H1.4 Z" />
        <rect className="cl-update-mark-ex" x="8.2" y="6.4" width="1.6" height="4.6" rx="0.8" />
        <circle className="cl-update-mark-ex" cx="9" cy="12.9" r="1" />
      </svg>
    )
  }
  const ring = placement === 'icon' && variant === 'full' && mark !== 'dot'
  const closed = mark === 'ring-full' || mark === 'ring-check'
  const filled = closed ? CIRCUMFERENCE : (CIRCUMFERENCE * Math.max(0, Math.min(100, progress ?? 0))) / 100
  // The empty ring (hollow) carries no progress arc at all; the check badge replaces the dot on a ready package
  const showArc = mark !== 'hollow'
  return (
    <>
      {ring && (
        <svg className={`cl-update-mark-ring${mark === 'ring-spin-dot' ? ' cl-update-mark-ring--spin' : ''}`} viewBox="0 0 30 30" aria-hidden="true" data-mark={mark}>
          <circle className="cl-update-mark-track" cx="15" cy="15" r={RADIUS} />
          {showArc && (
            <circle
              className="cl-update-mark-prog"
              cx="15" cy="15" r={RADIUS}
              strokeDasharray={mark === 'ring-spin-dot' ? '20 62' : `${filled.toFixed(2)} ${CIRCUMFERENCE.toFixed(2)}`}
            />
          )}
        </svg>
      )}
      {mark === 'ring-check' && ring ? (
        <span className={`${cls} cl-update-mark-chk`} aria-hidden="true" data-mark="check"><Check size={10} strokeWidth={3.5} aria-hidden /></span>
      ) : mark === 'hollow' && ring ? null : (
        // Where no ring is drawn (menu entry, phone menu button) the empty ring becomes an empty dot
        <span className={`${cls} cl-update-mark-dot${mark === 'hollow' ? ' cl-update-mark-dot--hollow' : ''}`} aria-hidden="true" data-mark="dot" />
      )}
    </>
  )
}
