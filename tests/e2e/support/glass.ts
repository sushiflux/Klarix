// Contrast on the sign-in glass card. The background there is a gradient with glows behind a frosted layer, so no single CSS colour exists.
// The page is screenshotted with all text and borders made transparent; what remains in and around an element is the real composite
// (glass over gradient over glow, fields and buttons with their own fill). Every sampled pixel counts, the worst ratio is reported.
import { inflateSync } from 'node:zlib'
import type { Page } from '@playwright/test'
import type { Measured } from './contrast.ts'

export interface GlassCheck {
  name: string
  selector: string
  min: number
  /** text: the text colour on the pixels inside; border: the border colour on the pixels around the element; fill: the own fill against the pixels around. */
  kind: 'text' | 'border' | 'fill'
}

type Rgb = [number, number, number]
interface Png { width: number; height: number; rgb: Uint8Array }

/** Minimal decoder for what Playwright writes: 8-bit RGB or RGBA, not interlaced. */
function decodePng(buf: Buffer): Png {
  let pos = 8
  let width = 0, height = 0, channels = 0
  const parts: Buffer[] = []
  while (pos < buf.length) {
    const length = buf.readUInt32BE(pos)
    const type = buf.toString('ascii', pos + 4, pos + 8)
    const body = buf.subarray(pos + 8, pos + 8 + length)
    if (type === 'IHDR') {
      width = body.readUInt32BE(0); height = body.readUInt32BE(4)
      if (body[8] !== 8 || body[12] !== 0) throw new Error('unsupported PNG (bit depth or interlace)')
      channels = body[9] === 6 ? 4 : body[9] === 2 ? 3 : 0
      if (!channels) throw new Error('unsupported PNG colour type ' + body[9])
    } else if (type === 'IDAT') parts.push(body)
    pos += 12 + length
  }
  const raw = inflateSync(Buffer.concat(parts))
  const stride = width * channels
  const out = new Uint8Array(width * height * channels)
  for (let y = 0; y < height; y += 1) {
    const filter = raw[y * (stride + 1)]
    const src = y * (stride + 1) + 1
    for (let i = 0; i < stride; i += 1) {
      const left = i >= channels ? out[y * stride + i - channels] : 0
      const up = y > 0 ? out[(y - 1) * stride + i] : 0
      const upLeft = y > 0 && i >= channels ? out[(y - 1) * stride + i - channels] : 0
      let v = raw[src + i]
      if (filter === 1) v += left
      else if (filter === 2) v += up
      else if (filter === 3) v += (left + up) >> 1
      else if (filter === 4) {
        const p = left + up - upLeft
        const pa = Math.abs(p - left), pb = Math.abs(p - up), pc = Math.abs(p - upLeft)
        v += pa <= pb && pa <= pc ? left : pb <= pc ? up : upLeft
      }
      out[y * stride + i] = v & 255
    }
  }
  const rgb = new Uint8Array(width * height * 3)
  for (let p = 0; p < width * height; p += 1) { rgb[p * 3] = out[p * channels]; rgb[p * 3 + 1] = out[p * channels + 1]; rgb[p * 3 + 2] = out[p * channels + 2] }
  return { width, height, rgb }
}

const lum = (c: Rgb) => {
  const f = (v: number) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4 }
  return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2])
}
const ratio = (a: Rgb, b: Rgb) => { const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x); return (hi + 0.05) / (lo + 0.05) }
const parseCss = (css: string): [number, number, number, number] => {
  const m = css.match(/rgba?\(([^)]+)\)/)
  if (!m) return [0, 0, 0, 0]
  const p = m[1].split(/[ ,/]+/).filter(Boolean).map(Number)
  return [p[0], p[1], p[2], p[3] ?? 1]
}

const HIDE = `.cl-login *, .cl-login *::placeholder { color: transparent !important; -webkit-text-fill-color: transparent !important; border-color: transparent !important;
  caret-color: transparent !important; text-shadow: none !important; box-shadow: none !important; transition: none !important; animation: none !important; outline: none !important; }
  .cl-login svg { visibility: hidden !important; } .cl-login [role="radio"]::after, .cl-login [role="radio"]::before { display: none !important; }`

export async function measureOnGlass(page: Page, checks: GlassCheck[]): Promise<Measured[]> {
  // colours must have settled (buttons and fields transition between their states)
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
  const infos = await page.evaluate((list) => list.map((c) => {
    const els = Array.from(document.querySelectorAll(c.selector)).filter((e) => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 })
    return els.map((el) => {
      const r = el.getBoundingClientRect()
      const s = getComputedStyle(el)
      return { x: r.x, y: r.y, w: r.width, h: r.height, color: s.color, border: s.borderTopColor, background: s.backgroundColor, text: (el.textContent ?? '').trim().slice(0, 24) }
    })
  }), checks)
  const style = await page.addStyleTag({ content: HIDE })
  await page.waitForTimeout(150)
  const png = decodePng(await page.screenshot())
  await style.evaluate((e) => (e as Element).remove())

  const px = (x: number, y: number): Rgb | null => {
    const ix = Math.round(x), iy = Math.round(y)
    if (ix < 0 || iy < 0 || ix >= png.width || iy >= png.height) return null
    const i = (iy * png.width + ix) * 3
    return [png.rgb[i], png.rgb[i + 1], png.rgb[i + 2]]
  }
  // pixels of a rectangle ring: from `a` to `b` px outside (negative = inside) the element box
  const band = (e: { x: number; y: number; w: number; h: number }, a: number, b: number): Rgb[] => {
    const out: Rgb[] = []
    for (let d = a; d <= b; d += 1) {
      for (let x = e.x - d; x <= e.x + e.w + d; x += 4) { const t = px(x, e.y - d), u = px(x, e.y + e.h + d); if (t) out.push(t); if (u) out.push(u) }
      for (let y = e.y - d; y <= e.y + e.h + d; y += 4) { const l = px(e.x - d, y), r = px(e.x + e.w + d, y); if (l) out.push(l); if (r) out.push(r) }
    }
    return out
  }
  const fillArea = (e: { x: number; y: number; w: number; h: number }, inset: number): Rgb[] => {
    const out: Rgb[] = []
    for (let y = e.y + inset; y <= e.y + e.h - inset; y += 3) for (let x = e.x + inset; x <= e.x + e.w - inset; x += 3) { const p = px(x, y); if (p) out.push(p) }
    return out
  }
  const over = (c: [number, number, number, number], base: Rgb): Rgb => [0, 1, 2].map((i) => c[i] * c[3] + base[i] * (1 - c[3])) as Rgb

  return checks.map((c, i) => {
    const els = infos[i]
    if (els.length === 0) return { name: c.name, ratio: 0, min: c.min, detail: `no visible element for ${c.selector}` }
    let worst = Infinity
    let detail = ''
    for (const e of els) {
      let samples: Rgb[]
      let fgOf: (b: Rgb) => Rgb
      if (c.kind === 'text') {
        // inset 4 px: stays inside the rounded corners of buttons and fields
        samples = fillArea(e, Math.max(1, Math.min(4, Math.floor(Math.min(e.w, e.h) / 2) - 1)))
        const col = parseCss(e.color)
        fgOf = (b) => over(col, b)
      } else if (c.kind === 'border') {
        // the edge of a control is marked by its frame against what lies around it (WCAG 1.4.11)
        samples = band(e, 2, 5)
        const col = parseCss(e.border)
        fgOf = (b) => over(col, b)
      } else {
        samples = band(e, 2, 5)
        const fillColour = fillArea(e, Math.min(6, e.h / 2 - 1)).reduce<Rgb>((_, p) => p, [0, 0, 0])
        const mid = px(e.x + e.w / 2, e.y + e.h - 4) ?? fillColour
        fgOf = () => mid
      }
      for (const b of samples) {
        const r = ratio(fgOf(b), b)
        if (r < worst) { worst = r; detail = `${c.selector} "${e.text}" fg rgb(${fgOf(b).map(Math.round)}) on rgb(${b})` }
      }
    }
    return { name: c.name, ratio: worst === Infinity ? 0 : Math.round(worst * 100) / 100, min: c.min, detail }
  })
}
