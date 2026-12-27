import { describe, expect, it } from 'vitest'
import { normalizeCatVariant, normalizeMonths, normalizeTrendVariant } from './dashboardLayout'

describe('stored chart views', () => {
  it('keeps every view of the chart it belongs to', () => {
    for (const v of ['bar', 'area', 'net', 'saved', 'donut']) expect(normalizeTrendVariant(v)).toBe(v)
    for (const v of ['bar', 'column', 'line', 'area', 'donut']) expect(normalizeCatVariant(v)).toBe(v)
  })

  it('still reads the former names of the rose chart', () => {
    expect(normalizeCatVariant('polar')).toBe('area')
    expect(normalizeCatVariant('polarArea')).toBe('area')
  })

  it('ignores what the chart does not have, so the default applies', () => {
    expect(normalizeTrendVariant('column')).toBeUndefined()
    expect(normalizeCatVariant('net')).toBeUndefined()
    for (const v of ['', 'pie', 3, null, undefined, {}]) {
      expect(normalizeTrendVariant(v)).toBeUndefined()
      expect(normalizeCatVariant(v)).toBeUndefined()
    }
  })
})

describe('stored period', () => {
  it('keeps whole months the server accepts', () => {
    for (const m of [1, 3, 6, 9, 12, 120]) expect(normalizeMonths(m)).toBe(m)
  })

  it('ignores everything else, so the default applies instead of an error on every visit', () => {
    for (const m of [0, -3, 1.5, 121, 1e9, Infinity, NaN, '6', null, undefined, {}, [6]]) expect(normalizeMonths(m)).toBeUndefined()
  })
})
