import type { ReactNode } from 'react'

export type StatTone = 'income' | 'expense' | 'action' | 'neutral'

interface Props {
  label: string
  value: string
  /** Material icon name. */
  icon: string
  /** Colour role of the tile's accent line and icon (income green, expense red, action blue, everything else neutral). */
  tone: StatTone
  subText?: ReactNode
}

/**
 * A figure tile. It only shows a number, so it does not look clickable: no hover lift, no pointer. The accent is a thin straight
 * line on the left edge (components/shared/stat-card.css), colours come from the theme tokens.
 */
export default function StatCard({ label, value, icon, tone, subText }: Props) {
  return (
    <div className="cl-statcard" data-tone={tone}>
      <div className="cl-statcard-top">
        <span className="cl-statcard-label">{label}</span>
        <span className="cl-statcard-icon" aria-hidden>
          <span className="material-icons">{icon}</span>
        </span>
      </div>
      <div className="cl-statcard-value">{value}</div>
      {subText && <div className="cl-statcard-sub">{subText}</div>}
    </div>
  )
}
