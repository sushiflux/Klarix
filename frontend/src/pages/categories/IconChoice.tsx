import type { ReactNode } from 'react'

/** One selectable icon of a short, fixed list (payment methods, lenders). Own markup so every button has a name and a pressed state. */
export default function IconChoice({ name, active, color, onSelect, children }: {
  name: string
  active: boolean
  color: string
  onSelect: () => void
  children: ReactNode
}) {
  return (
    <button
      type="button"
      aria-label={name}
      aria-pressed={active}
      className={`cl-icon-picker-btn${active ? ' active' : ''}`}
      style={active ? { borderColor: color, background: color + '22', color } : undefined}
      onClick={onSelect}
    >
      {children}
    </button>
  )
}
