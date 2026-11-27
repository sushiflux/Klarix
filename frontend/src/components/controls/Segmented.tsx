import { useCallback, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'

export interface SegmentedOption<T extends string> {
  value: T
  label: ReactNode
  icon?: ReactNode
  disabled?: boolean
}

interface Props<T extends string> {
  value: T
  onChange: (value: T) => void
  options: SegmentedOption<T>[]
  ariaLabel: string
  size?: 'md' | 'sm'
  /** Stretch the bar over the full width of its container. */
  fullWidth?: boolean
  className?: string
  /** Marks the control for the live helper (`useScreenHints`). */
  'data-hint'?: string
}

/**
 * One connected thin bar; the active segment carries a straight accent line in the primary colour on its bottom edge (full width, into the bar's corners).
 * When the options do not fit in one row it becomes a connected vertical list (accent on the left), never cut or scrolled sideways.
 * Styles: components.css (`.cl-seg*`).
 */
export default function Segmented<T extends string>({ value, onChange, options, ariaLabel, size = 'md', fullWidth, className = '', 'data-hint': hint }: Props<T>) {
  const wrapRef = useRef<HTMLDivElement>(null)
  const barRef = useRef<HTMLDivElement>(null)
  const naturalWidth = useRef(0)
  const [stacked, setStacked] = useState(false)

  // Measure the natural width of the bar in one row once, then compare it with the available width on every resize.
  const measure = useCallback(() => {
    const wrap = wrapRef.current
    const bar = barRef.current
    if (!wrap || !bar) return
    if (!stacked) naturalWidth.current = bar.scrollWidth
    setStacked(naturalWidth.current > wrap.clientWidth + 1)
  }, [stacked])

  useLayoutEffect(() => {
    measure()
    // The web font changes the natural width after the first measurement; measure again once it has loaded
    let alive = true
    void document.fonts?.ready.then(() => { if (alive) measure() })
    const wrap = wrapRef.current
    if (!wrap || typeof ResizeObserver === 'undefined') return () => { alive = false }
    const ro = new ResizeObserver(() => measure())
    ro.observe(wrap)
    return () => { alive = false; ro.disconnect() }
  }, [measure, options.length])

  const move = (e: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const enabled = options.map((o, i) => (o.disabled ? -1 : i)).filter((i) => i >= 0)
    const pos = enabled.indexOf(index)
    let next = -1
    if (e.key === 'ArrowRight' || e.key === 'ArrowDown') next = enabled[(pos + 1) % enabled.length]
    else if (e.key === 'ArrowLeft' || e.key === 'ArrowUp') next = enabled[(pos - 1 + enabled.length) % enabled.length]
    else if (e.key === 'Home') next = enabled[0]
    else if (e.key === 'End') next = enabled[enabled.length - 1]
    if (next < 0) return
    e.preventDefault()
    onChange(options[next].value)
    barRef.current?.querySelectorAll<HTMLButtonElement>('button')[next]?.focus()
  }

  return (
    <div ref={wrapRef} className={`cl-seg-wrap ${fullWidth ? 'cl-seg-wrap--full' : ''} ${className}`.trim()} data-hint={hint}>
      <div ref={barRef} className="cl-seg" role="radiogroup" aria-label={ariaLabel} data-size={size} data-stacked={stacked || undefined}>
        {options.map((o, i) => {
          const active = o.value === value
          return (
            <button
              key={o.value}
              type="button"
              role="radio"
              aria-checked={active}
              tabIndex={active ? 0 : -1}
              disabled={o.disabled}
              className="cl-seg-item"
              data-active={active || undefined}
              onClick={() => onChange(o.value)}
              onKeyDown={(e) => move(e, i)}
            >
              {o.icon}
              <span>{o.label}</span>
            </button>
          )
        })}
      </div>
    </div>
  )
}
