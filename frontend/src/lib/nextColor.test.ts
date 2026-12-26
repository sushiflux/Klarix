/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { hueAndChroma, nextColor } from './nextColor'

/** Deterministic random source (mulberry32). */
function seeded(seed: number): () => number {
  let a = seed
  return () => {
    a = (a + 0x6d2b79f5) | 0
    let t = Math.imul(a ^ (a >>> 15), 1 | a)
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

const hueDistance = (a: string, b: string) => {
  const d = Math.abs(hueAndChroma(a)!.hue - hueAndChroma(b)!.hue)
  return Math.min(d, 360 - d)
}

const rgb = (hex: string) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16))
const luminance = (channels: number[]) => {
  const [r, g, b] = channels.map((v) => v / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4))
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}
const contrast = (a: number[], b: number[]) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}
const over = (color: number[], surface: number[], alpha: number) => color.map((v, i) => Math.round(v * alpha + surface[i] * (1 - alpha)))

// The surfaces of the four looks, read from the tokens so that a changed surface is checked too
const tokens = readFileSync(fileURLToPath(new URL('../styles/tokens.css', import.meta.url)), 'utf-8').replaceAll('\r\n', '\n')
const block = (selector: string) => {
  const start = tokens.indexOf('\n' + selector)
  expect(start, selector).toBeGreaterThan(-1)
  return tokens.slice(start, tokens.indexOf('\n}', start))
}
const surfaces = (selector: string) => {
  const [card, inset, page] = ['--c-surface', '--c-surface-2', '--c-bg'].map((name) =>
    rgb(new RegExp(`${name}:\\s*(#[0-9a-f]{6})`, 'i').exec(block(selector))![1]))
  return { card, inset, page }
}
const LOOKS = {
  'Klassisch light': ':root {',
  'Klassisch dark': '[data-theme="dark"] {',
  'Leicht light': 'html[data-design="leicht"] {',
  'Leicht dark': 'html[data-design="leicht"][data-theme="dark"],',
}
// '22' of the category tiles and the 14% color-mix of the cards
const TINTS = [0x22 / 255, 0.14]

/** Every colour the function hands out while 80 entries are added one after the other, for several random sources. */
const sequences = [1, 2, 3, 4, 5].map((seed) => {
  const random = seeded(seed)
  const list: string[] = []
  for (let i = 0; i < 80; i++) list.push(nextColor(list, random))
  return list
})
// Every degree of the circle: the colour a fresh list gets for that draw
const wholeCircle = Array.from({ length: 360 }, (_, i) => nextColor([], () => i / 360))
const generated = [...new Set([...wholeCircle, ...sequences.flat()])].map(rgb)

describe('nextColor', () => {
  it('returns a lower-case #rrggbb value', () => {
    expect(nextColor([], seeded(1))).toMatch(/^#[0-9a-f]{6}$/)
  })

  it('varies with the random source when nothing is used yet', () => {
    expect(new Set([0, 0.25, 0.5, 0.75].map((r) => nextColor([], () => r))).size).toBe(4)
  })

  it('takes the opposite hue of a single used colour', () => {
    expect(hueDistance(nextColor(['#16a34a']), '#16a34a')).toBeGreaterThan(177)
  })

  it('takes the middle of the widest free arc', () => {
    const used = [0.07, 0.25, 0.4].map((r) => nextColor([], () => r))
    // the free arc runs from 144 degrees over blue to 25 degrees: its middle is near 265
    expect(Math.abs(hueAndChroma(nextColor(used))!.hue - 265)).toBeLessThan(5)
  })

  it('decides between equally wide arcs with the random source', () => {
    const pair = ['#c2185b', nextColor(['#c2185b'])]
    expect(hueDistance(nextColor(pair, () => 0), nextColor(pair, () => 0.99))).toBeGreaterThan(170)
  })

  it('ignores invalid and grey values', () => {
    const noise = ['', 'red', '#12', null, undefined, '#000000', '#ffffff', '#6b7280', '#9ca3af']
    expect(nextColor([...noise, '#2563eb'], seeded(1))).toBe(nextColor(['#2563eb'], seeded(1)))
    expect(nextColor(noise, () => 0.5)).toBe(nextColor([], () => 0.5))
  })

  it('understands the short hex form', () => {
    expect(nextColor(['#f00'], seeded(1))).toBe(nextColor(['#ff0000'], seeded(1)))
  })

  it('keeps the first sixteen entries at least 20 degrees apart', () => {
    for (const list of sequences) {
      const first = list.slice(0, 16)
      first.forEach((a, i) => first.slice(i + 1).forEach((b) => expect(hueDistance(a, b)).toBeGreaterThan(20)))
    }
  })

  it('never repeats a colour, and a full circle continues with a softer saturation', () => {
    for (const list of sequences) {
      expect(new Set(list).size).toBe(list.length)
      expect(Math.max(...list.slice(16, 28).map((c) => hueAndChroma(c)!.chroma))).toBeLessThan(0.08)
    }
  })

  it('stays clearly apart from the previous entry, also with many entries', () => {
    for (const list of sequences) {
      for (let i = 1; i < list.length; i++) {
        const [a, b] = [hueAndChroma(list[i - 1])!, hueAndChroma(list[i])!]
        expect(hueDistance(list[i - 1], list[i]) > 10 || Math.abs(a.chroma - b.chroma) > 0.02, `entry ${i}: ${list[i - 1]} ${list[i]}`).toBe(true)
      }
    }
  })

  it.each(Object.entries(LOOKS))('is readable in %s', (_look, selector) => {
    const { card, inset, page } = surfaces(selector)
    let dot = Infinity
    let tile = Infinity
    let hoveredTile = Infinity
    for (const color of generated) {
      for (const back of [card, inset, page]) dot = Math.min(dot, contrast(color, back))
      for (const alpha of TINTS) {
        tile = Math.min(tile, contrast(color, over(color, card, alpha)))
        hoveredTile = Math.min(hoveredTile, contrast(color, over(color, inset, alpha)))
      }
    }
    // dot and icon directly on any surface, and on the tinted tile of a card
    expect(dot).toBeGreaterThanOrEqual(3)
    expect(tile).toBeGreaterThanOrEqual(3)
    // The tile inside a hovered or selected row (tint over surface-2): no single hex reaches 3:1 there in light and dark at once
    expect(hoveredTile).toBeGreaterThanOrEqual(2.8)
  })
})
