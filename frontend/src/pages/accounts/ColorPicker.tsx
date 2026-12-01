import { useRef, type KeyboardEvent } from 'react'
import { PRESET_COLORS } from './constants'

interface Props {
  value: string
  onChange: (color: string) => void
  /** Accessible name of the whole group ("Farbe"). */
  label: string
  /** Accessible name of one swatch. */
  optionLabel: (color: string) => string
  /** Accessible name of the free colour input; without it only the presets are offered. */
  customLabel?: string
  disabled?: boolean
}

/**
 * Account colour: a radio group of swatches (arrow keys move the choice) and optionally a free colour input.
 * The selected swatch is marked by a ring, not by colour alone.
 */
export default function ColorPicker({ value, onChange, label, optionLabel, customLabel, disabled }: Props) {
  const groupRef = useRef<HTMLDivElement>(null)
  const selected = PRESET_COLORS.indexOf(value)
  const tabbable = selected >= 0 ? selected : 0

  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const step = e.key === 'ArrowRight' || e.key === 'ArrowDown' ? 1 : e.key === 'ArrowLeft' || e.key === 'ArrowUp' ? -1 : 0
    if (step === 0) return
    e.preventDefault()
    const next = (tabbable + step + PRESET_COLORS.length) % PRESET_COLORS.length
    onChange(PRESET_COLORS[next])
    groupRef.current?.querySelectorAll<HTMLElement>('[role="radio"]')[next]?.focus()
  }

  return (
    <div ref={groupRef} className="cl-color-picker flex min-h-(--target) flex-wrap items-center" role="radiogroup" aria-label={label} onKeyDown={onKeyDown}>
      {PRESET_COLORS.map((c, i) => (
        <button
          key={c}
          type="button"
          role="radio"
          aria-checked={value === c}
          aria-label={optionLabel(c)}
          tabIndex={i === tabbable ? 0 : -1}
          disabled={disabled}
          className="cl-color-swatch relative h-(--target) w-(--target) flex-none cursor-pointer rounded-sm p-0 [background:transparent] [border:none] disabled:cursor-not-allowed disabled:[opacity:0.5]"
          data-selected={value === c || undefined}
          style={{ ['--swatch' as string]: c }}
          onClick={() => onChange(c)}
        />
      ))}
      {customLabel && (
        <span className="cl-color-custom inline-flex h-(--target) w-(--target) items-center justify-center">
          <input type="color" aria-label={customLabel} value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)} />
        </span>
      )}
    </div>
  )
}
