import { describe, expect, it } from 'vitest'
import { contrastRatio, readableColor } from './contrast'

describe('readableColor', () => {
  it('keeps a colour that already stands out', () => {
    expect(readableColor('#3457d5', '#ffffff', '#111827')).toBe('#3457d5')
  })

  it('darkens a pale colour on a light surface and lightens a dark one on a dark surface', () => {
    for (const [color, surface, text] of [['#fde047', '#ffffff', '#111827'], ['#1b2838', '#272727', '#e8e8e8']]) {
      const result = readableColor(color, surface, text)
      expect(result).not.toBe(color)
      expect(contrastRatio(result, surface)).toBeGreaterThanOrEqual(3)
    }
  })

  it('leaves what it cannot read', () => {
    expect(readableColor('rebeccapurple', '#ffffff', '#111827')).toBe('rebeccapurple')
  })
})
