import { useMemo, useSyncExternalStore } from 'react'

/** Colours and font of the active theme and design, read from the CSS tokens (never hard-coded in a chart). */
export interface ChartTokens {
  font: string
  /** Type scale in layout pixels (--fs-xs, --fs-sm): axis figures; legend and tooltip */
  fontXs: number
  fontSm: number
  text: string
  text2: string
  text3: string
  surface: string
  surface2: string
  border: string
  borderStrong: string
  income: string
  expense: string
  action: string
}

const FALLBACK: ChartTokens = {
  font: 'Inter, sans-serif', fontXs: 12, fontSm: 13, text: '#111827', text2: '#4b5563', text3: '#5b6370', surface: '#ffffff', surface2: '#f3f4f6',
  border: '#e5e7eb', borderStrong: '#7d8590', income: '#15803d', expense: '#d02424', action: '#3457d5',
}

export function readChartTokens(): ChartTokens {
  if (typeof document === 'undefined') return FALLBACK
  const cs = getComputedStyle(document.documentElement)
  const v = (name: string, fallback: string) => cs.getPropertyValue(name).trim() || fallback
  const px = (name: string, fallback: number) => parseFloat(cs.getPropertyValue(name)) || fallback
  return {
    font: cs.fontFamily || FALLBACK.font,
    fontXs: px('--fs-xs', FALLBACK.fontXs),
    fontSm: px('--fs-sm', FALLBACK.fontSm),
    text: v('--c-text', FALLBACK.text),
    text2: v('--c-text-2', FALLBACK.text2),
    text3: v('--c-text-3', FALLBACK.text3),
    surface: v('--c-surface', FALLBACK.surface),
    surface2: v('--c-surface-2', FALLBACK.surface2),
    border: v('--c-border', FALLBACK.border),
    borderStrong: v('--c-border-strong', FALLBACK.borderStrong),
    income: v('--c-income', FALLBACK.income),
    expense: v('--c-expense', FALLBACK.expense),
    action: v('--c-action', FALLBACK.action),
  }
}

// The theme (data-theme) and the design (data-design) live as attributes on <html>; a change of either re-reads the tokens.
function subscribeTheme(onChange: () => void) {
  const observer = new MutationObserver(onChange)
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme', 'data-design'] })
  return () => observer.disconnect()
}
const themeKey = () => `${document.documentElement.getAttribute('data-theme') ?? ''}|${document.documentElement.getAttribute('data-design') ?? ''}`

/** Tokens of the active theme and design; the component re-renders when either changes. */
export function useChartTokens(): ChartTokens {
  const key = useSyncExternalStore(subscribeTheme, themeKey, () => '')
  return useMemo(() => {
    void key // cache key: the tokens change exactly when the theme or design attribute does
    return readChartTokens()
  }, [key])
}

const reducedQuery = () => window.matchMedia('(prefers-reduced-motion: reduce)')

/** True while the system asks for reduced motion. */
export function usePrefersReducedMotion(): boolean {
  return useSyncExternalStore(
    (onChange) => {
      const q = reducedQuery()
      q.addEventListener('change', onChange)
      return () => q.removeEventListener('change', onChange)
    },
    () => reducedQuery().matches,
    () => false,
  )
}

/** "#rrggbb" or "#rgb" plus an alpha value as rgba(); anything else is returned unchanged. */
export function withAlpha(color: string, alpha: number): string {
  const m = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(color.trim())
  if (!m) return color
  let hex = m[1]
  if (hex.length === 3) hex = hex.split('').map((c) => c + c).join('')
  const n = parseInt(hex, 16)
  return `rgba(${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}, ${alpha})`
}

const HTML_ESCAPES: Record<string, string> = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }

/** Escapes text that goes into an ECharts HTML tooltip (category names are user input). */
export function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (ch) => HTML_ESCAPES[ch])
}
