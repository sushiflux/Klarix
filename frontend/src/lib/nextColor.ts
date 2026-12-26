// Start colour of a NEW entry (category, payment method, lender, savings goal, loan): the hue farthest from the ones already in use,
// taken from the whole colour circle. Only a suggestion for the form; a saved colour is never changed.
//
// Every colour has the same relative luminance, so one hex value works as icon and dot in all themes and designs: at least 3:1
// against surface, surface-2 and bg, and on the tinted tile of its own colour on a card (asserted in nextColor.test.ts against
// tokens.css). The window that satisfies light and dark at once is narrow, so entries beyond a full hue circle are told apart by
// saturation, not by lightness.

/** WCAG relative luminance of every generated colour. */
const LUMINANCE = 0.223
/** OKLCH chroma of the two bands: vivid (cut to what the hue can show in sRGB), then soft once the circle is full. */
const BANDS = [0.19, 0.065]
/** Used colours below this chroma are greys and say nothing about a hue. */
const GREY_CHROMA = 0.05
/** A new hue keeps at least this distance (degrees) to its neighbours; closer than that, the next saturation band is used. */
const MIN_DISTANCE = 15
/** Gaps this close (degrees) count as equal; rounding to hex shifts hues a little. */
const TIE = 2

type Rgb = [number, number, number]

const toLinear = (c: number) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4)
const toGamma = (c: number) => (c <= 0.0031308 ? 12.92 * c : 1.055 * c ** (1 / 2.4) - 0.055)
const luminance = ([r, g, b]: Rgb) => 0.2126 * r + 0.7152 * g + 0.0722 * b

function oklchToLinear(l: number, c: number, h: number): Rgb {
  const a = c * Math.cos((h * Math.PI) / 180)
  const b = c * Math.sin((h * Math.PI) / 180)
  const x = (l + 0.3963377774 * a + 0.2158037573 * b) ** 3
  const y = (l - 0.1055613458 * a - 0.0638541728 * b) ** 3
  const z = (l - 0.0894841775 * a - 1.291485548 * b) ** 3
  return [
    4.0767416621 * x - 3.3077115913 * y + 0.2309699292 * z,
    -1.2684380046 * x + 2.6097574011 * y - 0.3413193965 * z,
    -0.0041960863 * x - 0.7034186147 * y + 1.707614701 * z,
  ]
}

const inGamut = (rgb: Rgb) => rgb.every((v) => v >= -1e-6 && v <= 1 + 1e-6)

/** The colour of a hue at the fixed luminance, with the given chroma or the most sRGB can show there. */
function colorAt(hue: number, chroma: number): { hex: string; chroma: number } {
  let low = 0
  let high = 1
  let rgb: Rgb = [0, 0, 0]
  let used = chroma
  for (let i = 0; i < 24; i++) {
    const l = (low + high) / 2
    used = chroma
    if (!inGamut(oklchToLinear(l, used, hue))) {
      let min = 0
      let max = chroma
      for (let j = 0; j < 20; j++) {
        const mid = (min + max) / 2
        if (inGamut(oklchToLinear(l, mid, hue))) min = mid
        else max = mid
      }
      used = min
    }
    rgb = oklchToLinear(l, used, hue).map((v) => Math.min(1, Math.max(0, v))) as Rgb
    if (luminance(rgb) < LUMINANCE) low = l
    else high = l
  }
  const hex = '#' + rgb.map((v) => Math.round(toGamma(v) * 255).toString(16).padStart(2, '0')).join('')
  return { hex, chroma: used }
}

/** Hue (degrees) and chroma in OKLCH of a #rrggbb or #rgb value; null for anything else. */
export function hueAndChroma(value: string): { hue: number; chroma: number } | null {
  const match = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(value.trim())
  if (!match) return null
  const digits = match[1].length === 3 ? [...match[1]].map((d) => d + d).join('') : match[1]
  const [r, g, b] = [0, 2, 4].map((i) => toLinear(parseInt(digits.slice(i, i + 2), 16) / 255))
  const x = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
  const y = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
  const z = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
  const labA = 1.9779984951 * x - 2.428592205 * y + 0.4505937099 * z
  const labB = 0.0259040371 * x + 0.7827717662 * y - 0.808675766 * z
  return { hue: ((Math.atan2(labB, labA) * 180) / Math.PI + 360) % 360, chroma: Math.hypot(labA, labB) }
}

/** The middle of the widest free arc of the hue circle and its distance to the neighbours; equally wide arcs are drawn by lot. */
function freestHue(hues: number[], random: () => number): { hue: number; distance: number } {
  if (hues.length === 0) return { hue: random() * 360, distance: 180 }
  const sorted = [...hues].sort((a, b) => a - b)
  const gaps = sorted.map((from, i) => ({ from, size: (i + 1 < sorted.length ? sorted[i + 1] : sorted[0] + 360) - from }))
  const widest = Math.max(...gaps.map((g) => g.size))
  const equal = gaps.filter((g) => g.size >= widest - TIE)
  const gap = equal[Math.floor(random() * equal.length)]
  return { hue: (gap.from + gap.size / 2) % 360, distance: gap.size / 2 }
}

/**
 * Suggests the colour of the next entry. `used` are the colours of the existing entries of the same kind; invalid and grey
 * values are ignored. `random` decides where nothing else does (no colour yet, equally good places).
 */
export function nextColor(used: readonly (string | null | undefined)[], random: () => number = Math.random): string {
  const taken = used.flatMap((value) => {
    const color = value ? hueAndChroma(value) : null
    return color && color.chroma >= GREY_CHROMA ? [color] : []
  })

  let band = 0
  let pick = freestHue(taken.map((c) => c.hue), random)
  if (pick.distance < MIN_DISTANCE) {
    // The circle is full: look at each saturation band on its own and take the one with the most room
    const members: number[][] = BANDS.map(() => [])
    for (const c of taken) {
      const limit = (colorAt(c.hue, BANDS[0]).chroma + BANDS[1]) / 2
      members[c.chroma >= limit ? 0 : 1].push(c.hue)
    }
    const places = members.map((hues, i) => ({ band: i, ...freestHue(hues, random) }))
    const room = Math.max(...places.map((p) => p.distance))
    const equal = places.filter((p) => p.distance >= room - TIE / 2)
    const place = equal[Math.floor(random() * equal.length)]
    band = place.band
    pick = place
  }

  // With hundreds of entries the rounded hex can hit an existing one: move on until it is new
  const existing = new Set(used.map((value) => value?.toLowerCase()))
  let hex = colorAt(pick.hue, BANDS[band]).hex
  for (let step = 1; step < 360 && existing.has(hex); step++) hex = colorAt((pick.hue + step) % 360, BANDS[band]).hex
  return hex
}
