import { useId, type ReactNode } from 'react'
import { Check, Minus } from '@phosphor-icons/react'

interface Props {
  checked: boolean
  onChange: (checked: boolean) => void
  /** Visible label next to the switch. Without it `aria-label` is required. */
  label?: ReactNode
  'aria-label'?: string
  disabled?: boolean
  id?: string
  className?: string
  /** Marks the control for the live helper (`useScreenHints`). */
  'data-hint'?: string
}

/**
 * The one on/off switch of the app (role="switch"), shape "S3" (decision 2 of 2026-11-26): fully rounded track 42 x 24 px with a fine
 * inner edge, round 18 px knob with a soft shadow, a fine check in the knob when on and a dash when off, both in the state colour
 * (--c-toggle-on green / --c-toggle-off red). The state is therefore never shown by colour alone. The hit area is 48 x 48 px
 * (invisible), the slide takes 0.2 s and is switched off under prefers-reduced-motion. Styles: components.css (`.cl-sw*`).
 */
export default function Toggle({ checked, onChange, label, 'aria-label': ariaLabel, disabled, id, className = '', 'data-hint': hint }: Props) {
  const autoId = useId()
  const labelId = `${autoId}-label`
  return (
    <span className={`cl-sw ${className}`.trim()} data-checked={checked} data-disabled={disabled || undefined} data-hint={hint}>
      <button
        type="button"
        role="switch"
        id={id}
        aria-checked={checked}
        aria-label={label ? undefined : ariaLabel}
        aria-labelledby={label ? labelId : undefined}
        disabled={disabled}
        className="cl-sw-track"
        onClick={() => onChange(!checked)}
      >
        <span className="cl-sw-knob" aria-hidden>
          {checked ? <Check size={10} weight="bold" /> : <Minus size={10} weight="bold" />}
        </span>
      </button>
      {label && (
        <span id={labelId} className="cl-sw-label" onClick={() => !disabled && onChange(!checked)}>
          {label}
        </span>
      )}
    </span>
  )
}
