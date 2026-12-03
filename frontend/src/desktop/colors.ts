// The host paints the window border and the DWM caption in the page's colours (shell.appearance, #RRGGBB). The tokens are CSS variables
// that may resolve to rgb(), color(srgb …) or color-mix() results, so the value is read from the computed style and normalised here.

const clamp = (n: number) => Math.max(0, Math.min(255, Math.round(n)))
const hex2 = (n: number) => clamp(n).toString(16).padStart(2, '0').toUpperCase()

export const rgbToHex = (r: number, g: number, b: number): string => `#${hex2(r)}${hex2(g)}${hex2(b)}`

/** Reads "rgb(1, 2, 3)", "rgba(1 2 3 / 0.5)" and "color(srgb 0.1 0.2 0.3)" (computed values of Chromium). Anything else: null. */
export function parseComputedColor(value: string): string | null {
  const v = value.trim().toLowerCase()
  const rgb = /^rgba?\(\s*([\d.]+)[\s,]+([\d.]+)[\s,]+([\d.]+)\s*(?:[,/]\s*[\d.%]+\s*)?\)$/.exec(v)
  if (rgb) return rgbToHex(Number(rgb[1]), Number(rgb[2]), Number(rgb[3]))
  const srgb = /^color\(\s*srgb\s+([\d.]+)\s+([\d.]+)\s+([\d.]+)\s*(?:\/\s*[\d.%]+\s*)?\)$/.exec(v)
  if (srgb) return rgbToHex(Number(srgb[1]) * 255, Number(srgb[2]) * 255, Number(srgb[3]) * 255)
  return null
}

/** Value of a colour token (`--c-topbar-bg`) as #RRGGBB, or null when it cannot be resolved. */
export function resolveTokenHex(token: string): string | null {
  const probe = document.createElement('span')
  probe.style.cssText = `position:absolute;visibility:hidden;pointer-events:none;background-color:var(${token})`
  document.body.appendChild(probe)
  try {
    const computed = getComputedStyle(probe).backgroundColor
    const direct = parseComputedColor(computed)
    if (direct) return direct
    // color-mix() and friends: let a canvas rasterise one pixel
    const ctx = document.createElement('canvas').getContext('2d', { willReadFrequently: true })
    if (!ctx) return null
    ctx.canvas.width = ctx.canvas.height = 1
    ctx.fillStyle = computed
    ctx.fillRect(0, 0, 1, 1)
    const [r, g, b] = ctx.getImageData(0, 0, 1, 1).data
    return rgbToHex(r, g, b)
  } finally {
    probe.remove()
  }
}
