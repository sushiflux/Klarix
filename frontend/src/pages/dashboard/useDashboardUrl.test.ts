import { describe, expect, it } from 'vitest'
import { parseRange } from './useDashboardUrl'

describe('individual period from the address', () => {
  it('takes two real days in order', () => {
    expect(parseRange('2026-01-01', '2026-03-31')).toEqual({ from: '2026-01-01', to: '2026-03-31' })
    expect(parseRange('2028-02-29', '2028-02-29')).toEqual({ from: '2028-02-29', to: '2028-02-29' })
  })

  it('ignores days that do not exist: formatting them would crash the page', () => {
    for (const day of ['2026-99-99', '2026-13-01', '2026-00-10', '2026-02-31', '2027-02-29']) {
      expect(parseRange(day, day)).toBeNull()
      expect(parseRange('2026-01-01', day)).toBeNull()
    }
  })

  it('ignores a missing, reversed or malformed period', () => {
    expect(parseRange(null, '2026-03-31')).toBeNull()
    expect(parseRange('2026-01-01', null)).toBeNull()
    expect(parseRange('2026-03-31', '2026-01-01')).toBeNull()
    for (const text of ['', '2026-1-1', '2026-01-01T00:00', '2026-01-01\n', '<img src=x>']) expect(parseRange(text, '2026-12-31')).toBeNull()
  })
})
