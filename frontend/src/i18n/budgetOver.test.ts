import { describe, expect, it } from 'vitest'
import i18n from './index'

// The spoken and tooltip text of the budget badge in the sidebar: singular and plural through the catalogue.
describe('sidebar budget badge text', () => {
  it('German singular and plural', () => {
    expect(i18n.t('nav.budgetOver', { ns: 'frame', lng: 'de', count: 1 })).toBe('1 Budget in diesem Monat überschritten')
    expect(i18n.t('nav.budgetOver', { ns: 'frame', lng: 'de', count: 2 })).toBe('2 Budgets in diesem Monat überschritten')
  })

  it('English singular and plural', () => {
    expect(i18n.t('nav.budgetOver', { ns: 'frame', lng: 'en', count: 1 })).toBe('1 budget over limit this month')
    expect(i18n.t('nav.budgetOver', { ns: 'frame', lng: 'en', count: 2 })).toBe('2 budgets over limit this month')
  })

  it('a count above 99 is spoken in full', () => {
    expect(i18n.t('nav.budgetOver', { ns: 'frame', lng: 'en', count: 120 })).toBe('120 budgets over limit this month')
  })
})
