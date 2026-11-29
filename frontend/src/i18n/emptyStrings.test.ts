import { describe, expect, it } from 'vitest'
import i18n from './index'

// Regression: an empty catalogue value is deliberate (English credit line "Made with ♥" has nothing after the heart) and must
// not be replaced by the key name.
describe('empty catalogue strings', () => {
  it('English credit line has an empty "after" part, not the key name', () => {
    expect(i18n.t('credit.before', { ns: 'frame', lng: 'en' })).toBe('Made with')
    expect(i18n.t('credit.after', { ns: 'frame', lng: 'en' })).toBe('')
  })

  it('German credit line keeps its text after the heart', () => {
    expect(i18n.t('credit.before', { ns: 'frame', lng: 'de' })).toBe('Mit')
    expect(i18n.t('credit.after', { ns: 'frame', lng: 'de' })).toBe('gemacht')
  })
})
