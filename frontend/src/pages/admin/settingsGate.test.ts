import { describe, expect, it } from 'vitest'
import { FORM_CARDS, lockedWhileLoading, SELF_CONTAINED_CARDS } from './settingsGate'

describe('lockedWhileLoading', () => {
  it('locks the form cards until the settings are in', () => {
    for (const card of FORM_CARDS) {
      expect(lockedWhileLoading(card, false)).toBe(true)
      expect(lockedWhileLoading(card, true)).toBe(false)
    }
  })

  it('never locks the self-contained cards (backup, folders, update check, cache), also not after a failed load', () => {
    for (const card of SELF_CONTAINED_CARDS) {
      expect(lockedWhileLoading(card, false)).toBe(false)
      expect(lockedWhileLoading(card, true)).toBe(false)
    }
  })

  it('the two groups do not overlap', () => {
    expect(FORM_CARDS.filter((c) => SELF_CONTAINED_CARDS.includes(c))).toEqual([])
  })
})
