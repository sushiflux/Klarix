// Contrast helpers for colours that come from user data (category colours). Hex colours only; anything else is returned unchanged.

function channels(color: string): [number, number, number] | null {
  const m = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(color.trim())
  if (!m) return null
  let hex = m[1]
  if (hex.length === 3) hex = hex.split('').map((c) => c + c).join('')
  const n = parseInt(hex, 16)
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255]
}

function luminance([r, g, b]: [number, number, number]): number {
  const linear = (v: number) => (v / 255 <= 0.04045 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4)
  return 0.2126 * linear(r) + 0.7152 * linear(g) + 0.0722 * linear(b)
}

/** WCAG contrast ratio of two hex colours; 1 when either cannot be read. */
export function contrastRatio(a: string, b: string): number {
  const x = channels(a)
  const y = channels(b)
  if (!x || !y) return 1
  const [hi, lo] = [luminance(x), luminance(y)].sort((p, q) => q - p)
  return (hi + 0.05) / (lo + 0.05)
}

/** The colour itself when it stands out enough against `background`, else mixed towards `toward` (the text colour) until it does. */
export function readableColor(color: string, background: string, toward: string, min = 3): string {
  const from = channels(color)
  const to = channels(toward)
  if (!from || !to || !channels(background)) return color
  if (contrastRatio(color, background) >= min) return color
  for (let share = 0.1; share < 1; share += 0.1) {
    const mixed = '#' + from.map((v, i) => Math.round(v + (to[i] - v) * share).toString(16).padStart(2, '0')).join('')
    if (contrastRatio(mixed, background) >= min) return mixed
  }
  return toward
}
