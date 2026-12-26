import { useId } from 'react'
import { useTranslation } from 'react-i18next'
import { Check } from '@phosphor-icons/react'

interface Props {
  label: string
  value: string
  onChange: (hex: string) => void
  presets: readonly string[]
  /** Namespace of the page (for the "Colour #..." labels). */
  ns: string
}

/** Colour choice: preset swatches plus the browser's colour input. Colours are user data, so they are the one place hex values appear. */
export default function ColorField({ label, value, onChange, presets, ns }: Props) {
  const { t } = useTranslation(ns)
  const id = useId()
  // A colour that is none of the presets (a new entry starts with one) is marked on the colour input instead of a swatch
  const custom = !presets.some((hex) => hex.toLowerCase() === value.toLowerCase())
  return (
    <div className="cl-field" role="group" aria-labelledby={id}>
      <span id={id} className="cl-field-label">{label}</span>
      <div className="cl-pick-row">
        {presets.map((hex) => {
          const on = value.toLowerCase() === hex.toLowerCase()
          return (
            <button
              key={hex}
              type="button"
              className="cl-pick-btn"
              aria-pressed={on}
              aria-label={t('color.option', { hex })}
              onClick={() => onChange(hex)}
            >
              <span className="cl-swatch" style={{ ['--swatch' as string]: hex }}>
                {on && <Check size={14} weight="bold" aria-hidden />}
              </span>
            </button>
          )
        })}
        <input
          type="color"
          className="cl-color-input"
          value={/^#[0-9a-f]{6}$/i.test(value) ? value : '#6366f1'}
          aria-label={t('color.custom')}
          data-selected={custom || undefined}
          onChange={(e) => onChange(e.target.value)}
        />
      </div>
    </div>
  )
}
