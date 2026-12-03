import { describe, expect, it } from 'vitest'
import { parseComputedColor, rgbToHex } from './colors'

describe('colours for shell.appearance', () => {
  it('formats upper-case #RRGGBB and clamps', () => {
    expect(rgbToHex(22, 27, 34)).toBe('#161B22')
    expect(rgbToHex(300, -4, 255.4)).toBe('#FF00FF')
  })

  it.each([
    ['rgb(22, 27, 34)', '#161B22'],
    ['rgba(255, 255, 255, 1)', '#FFFFFF'],
    ['rgb(22 27 34 / 0.5)', '#161B22'],
    ['color(srgb 1 0 0.5)', '#FF0080'],
    ['color(srgb 0.1 0.2 0.3 / 1)', '#1A334D'],
  ])('reads %s', (input, hex) => {
    expect(parseComputedColor(input)).toBe(hex)
  })

  it.each([['red'], ['color-mix(in srgb, red 50%, blue)'], ['transparent'], ['']])('does not guess %j', (input) => {
    expect(parseComputedColor(input)).toBeNull()
  })
})
