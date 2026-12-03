import { describe, expect, it } from 'vitest'
import { tidyDisplay } from './version'

describe('tidyDisplay', () => {
  it('drops the empty parentheses of the development channel', () => {
    expect(tidyDisplay('v2026.12.13.0.80 ()')).toBe('v2026.12.13.0.80')
    expect(tidyDisplay('v2026.12.13.0.80 (  )')).toBe('v2026.12.13.0.80')
  })

  it('keeps a symbol in the parentheses and plain release strings', () => {
    expect(tidyDisplay('2026.12.12.0.88 (α)')).toBe('2026.12.12.0.88 (α)')
    expect(tidyDisplay('2026.12.12')).toBe('2026.12.12')
  })
})
