// Real contrast ratios (WCAG 2.2) read from the live CSS of the running app: token pairs resolved through getComputedStyle on <html>, and the
// colours of real elements against the background that is really behind them. Nothing is copied from a table.
import type { Page } from '@playwright/test'

export interface TokenPair {
  name: string
  /** A CSS custom property, e.g. "--c-text". */
  fg: string
  /** A custom property, or "--tint@--base" for a translucent tint over a base colour. */
  bg: string
  /** 4.5 for body text, 3 for large text and meaningful UI parts. */
  min: number
}

export interface ElementCheck {
  name: string
  selector: string
  min: number
  /**
   * "text" compares the text colour with the effective background, "border" compares the border colour (inputs), "fill" the own fill (the background of
   * an HTML element, the SVG fill of a shape) and "stroke" the SVG stroke, each against what is behind the element.
   */
  kind: 'text' | 'border' | 'fill' | 'stroke'
}

export interface Measured {
  name: string
  ratio: number
  min: number
  detail: string
}

type PairInput = { pairs: TokenPair[] }

/** Token pairs: a pair whose token is not defined in the active design is reported with ratio 0 and the detail "undefined". */
export async function measureTokenPairs(page: Page, pairs: TokenPair[]): Promise<Measured[]> {
  return page.evaluate(({ pairs }: PairInput) => {
    type Rgba = [number, number, number, number]
    const root = document.documentElement
    const rootStyle = getComputedStyle(root)
    const probe = document.createElement('span')
    probe.style.cssText = 'position:fixed;left:-9999px;top:0;visibility:hidden'
    root.appendChild(probe)

    const parse = (css: string): Rgba => {
      const m = css.match(/rgba?\(([^)]+)\)/)
      if (!m) throw new Error(`cannot parse colour "${css}"`)
      const parts = m[1].split(/[ ,/]+/).filter(Boolean).map(Number)
      return [parts[0], parts[1], parts[2], parts[3] ?? 1]
    }
    const resolve = (token: string): Rgba | null => {
      if (rootStyle.getPropertyValue(token).trim() === '') return null
      probe.style.color = ''
      probe.style.color = `var(${token})`
      return parse(getComputedStyle(probe).color)
    }
    const over = (top: Rgba, base: Rgba): Rgba => {
      const a = top[3] + base[3] * (1 - top[3])
      const c = (i: number) => (top[i] * top[3] + base[i] * base[3] * (1 - top[3])) / (a || 1)
      return [c(0), c(1), c(2), a]
    }
    const lum = (c: Rgba) => {
      const f = (v: number) => {
        const s = v / 255
        return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
      }
      return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2])
    }
    const ratio = (a: Rgba, b: Rgba) => {
      const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x)
      return (hi + 0.05) / (lo + 0.05)
    }

    const page = resolve('--c-bg') ?? [255, 255, 255, 1]
    const solid = (c: Rgba, base: Rgba): Rgba => (c[3] < 1 ? over(c, base) : c)

    const out: { name: string; ratio: number; min: number; detail: string }[] = []
    for (const pair of pairs) {
      const [tint, base] = pair.bg.split('@')
      const baseColour = base ? resolve(base) : null
      let bg = resolve(tint)
      const fg = resolve(pair.fg)
      if (!fg || !bg || (base && !baseColour)) {
        out.push({ name: pair.name, ratio: 0, min: pair.min, detail: `undefined token (${[!fg && pair.fg, !bg && tint, base && !baseColour && base].filter(Boolean).join(', ')})` })
        continue
      }
      bg = solid(bg, baseColour ? solid(baseColour, page) : page)
      const fgSolid = solid(fg, bg)
      out.push({ name: pair.name, ratio: Math.round(ratio(fgSolid, bg) * 100) / 100, min: pair.min, detail: `${pair.fg} on ${pair.bg}` })
    }
    probe.remove()
    return out
  }, { pairs })
}

/** Real elements: colour (or border colour) against the opaque background that is really behind them. */
export async function measureElements(page: Page, checks: ElementCheck[]): Promise<Measured[]> {
  return page.evaluate(({ checks }: { checks: ElementCheck[] }) => {
    type Rgba = [number, number, number, number]
    const parse = (css: string): Rgba => {
      const m = css.match(/rgba?\(([^)]+)\)/)
      if (!m) return [0, 0, 0, 0]
      const parts = m[1].split(/[ ,/]+/).filter(Boolean).map(Number)
      return [parts[0], parts[1], parts[2], parts[3] ?? 1]
    }
    const over = (top: Rgba, base: Rgba): Rgba => {
      const a = top[3] + base[3] * (1 - top[3])
      const c = (i: number) => (top[i] * top[3] + base[i] * base[3] * (1 - top[3])) / (a || 1)
      return [c(0), c(1), c(2), a]
    }
    const lum = (c: Rgba) => {
      const f = (v: number) => {
        const s = v / 255
        return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
      }
      return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2])
    }
    const ratio = (a: Rgba, b: Rgba) => {
      const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x)
      return (hi + 0.05) / (lo + 0.05)
    }
    // The background that is really behind an element: its own fill and its ancestors' fills, composited from the top down
    const backdrop = (el: Element, includeSelf: boolean): { colour: Rgba; image: boolean } => {
      const layers: Rgba[] = []
      let image = false
      for (let node: Element | null = includeSelf ? el : el.parentElement; node; node = node.parentElement) {
        const style = getComputedStyle(node)
        if (style.backgroundImage !== 'none') image = true
        const c = parse(style.backgroundColor)
        if (c[3] > 0) layers.push(c)
        if (c[3] >= 1) break
      }
      let acc: Rgba = [255, 255, 255, 1]
      for (const layer of layers.reverse()) acc = over(layer, acc)
      return { colour: acc, image }
    }
    const visible = (el: Element) => {
      const r = el.getBoundingClientRect()
      const s = getComputedStyle(el)
      return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'
    }

    const out: { name: string; ratio: number; min: number; detail: string }[] = []
    for (const check of checks) {
      const els = Array.from(document.querySelectorAll(check.selector)).filter(visible)
      if (els.length === 0) {
        out.push({ name: check.name, ratio: 0, min: check.min, detail: `no visible element for ${check.selector}` })
        continue
      }
      // The worst of all matching elements counts
      let worst = Infinity
      let detail = ''
      for (const el of els) {
        const style = getComputedStyle(el)
        const back = backdrop(el, check.kind === 'text' ? true : false)
        if (back.image) continue
        const raw =
          check.kind === 'text' ? parse(style.color)
          : check.kind === 'stroke' ? parse(style.stroke)
          : check.kind === 'fill' ? parse(el instanceof SVGElement ? style.fill : style.backgroundColor)
          : parse(style.borderTopColor)
        const fg = raw[3] < 1 ? over(raw, back.colour) : raw
        const r = ratio(fg, back.colour)
        if (r < worst) {
          worst = r
          detail = `${check.selector} "${(el.textContent ?? '').trim().slice(0, 24)}" fg rgb(${fg.slice(0, 3).map(Math.round)}) on rgb(${back.colour.slice(0, 3).map(Math.round)})`
        }
      }
      out.push({ name: check.name, ratio: worst === Infinity ? 0 : Math.round(worst * 100) / 100, min: check.min, detail: worst === Infinity ? `all matches sit on a gradient or image (${check.selector})` : detail })
    }
    return out
  }, { checks })
}

export interface Offender {
  text: string
  selector: string
  ratio: number
  min: number
  fg: string
  bg: string
}

/**
 * Every visible piece of text on the page against the background really behind it (4.5:1, 3:1 for large text). Disabled controls, hidden helper text and
 * text over gradients or images are not measured (WCAG exempts disabled controls; a gradient has no single background colour).
 */
export async function sweepText(page: Page): Promise<{ checked: number; offenders: Offender[] }> {
  return page.evaluate(() => {
    type Rgba = [number, number, number, number]
    const parse = (css: string): Rgba => {
      const m = css.match(/rgba?\(([^)]+)\)/)
      if (!m) return [0, 0, 0, 0]
      const parts = m[1].split(/[ ,/]+/).filter(Boolean).map(Number)
      return [parts[0], parts[1], parts[2], parts[3] ?? 1]
    }
    const over = (top: Rgba, base: Rgba): Rgba => {
      const a = top[3] + base[3] * (1 - top[3])
      const c = (i: number) => (top[i] * top[3] + base[i] * base[3] * (1 - top[3])) / (a || 1)
      return [c(0), c(1), c(2), a]
    }
    const lum = (c: Rgba) => {
      const f = (v: number) => {
        const s = v / 255
        return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
      }
      return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2])
    }
    const ratio = (a: Rgba, b: Rgba) => {
      const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x)
      return (hi + 0.05) / (lo + 0.05)
    }
    const describe = (el: Element) => `${el.tagName.toLowerCase()}${el.className && typeof el.className === 'string' ? '.' + el.className.trim().split(/\s+/).slice(0, 2).join('.') : ''}`

    const offenders: { text: string; selector: string; ratio: number; min: number; fg: string; bg: string }[] = []
    let checked = 0
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    const seen = new Set<Element>()
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const text = (node.nodeValue ?? '').trim()
      const el = node.parentElement
      if (!text || !el || seen.has(el)) continue
      seen.add(el)
      if (['SCRIPT', 'STYLE', 'NOSCRIPT'].includes(el.tagName)) continue
      if (el.closest('[aria-hidden="true"], .cl-sr-only, [disabled], [aria-disabled="true"], .cl-reserved-ghost, [inert]')) continue
      // Icon fonts draw pictograms through ligature text ("work", "home"): decorative next to the written name, not text
      if (/material/i.test(getComputedStyle(el).fontFamily)) continue
      const rect = el.getBoundingClientRect()
      const style = getComputedStyle(el)
      if (rect.width === 0 || rect.height === 0 || style.visibility === 'hidden' || style.display === 'none') continue

      // backdrop + opacity of the whole chain
      let opacity = 1
      let image = false
      const layers: Rgba[] = []
      for (let n: Element | null = el; n; n = n.parentElement) {
        const s = getComputedStyle(n)
        opacity *= Number(s.opacity)
        if (s.backgroundImage !== 'none') image = true
        const c = parse(s.backgroundColor)
        if (c[3] > 0) layers.push(c)
        if (c[3] >= 1 && !image) break
      }
      if (image) continue
      let back: Rgba = [255, 255, 255, 1]
      for (const l of layers.reverse()) back = over(l, back)
      const raw = parse(style.color)
      const fg = over([raw[0], raw[1], raw[2], raw[3] * opacity], back)
      const size = parseFloat(style.fontSize)
      const bold = Number(style.fontWeight) >= 700
      const min = size >= 24 || (size >= 18.66 && bold) ? 3 : 4.5
      const r = ratio(fg, back)
      checked += 1
      if (r < min) {
        offenders.push({ text: text.slice(0, 40), selector: describe(el), ratio: Math.round(r * 100) / 100, min, fg: `rgb(${fg.slice(0, 3).map(Math.round)})`, bg: `rgb(${back.slice(0, 3).map(Math.round)})` })
      }
    }
    return { checked, offenders }
  })
}
