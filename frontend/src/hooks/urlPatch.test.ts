import { describe, expect, it } from 'vitest'
import { patchSearch } from './urlPatch'

describe('patchSearch', () => {
  it('sets several keys in one patch and keeps the others', () => {
    expect(patchSearch('?tab=users&page=2', { dialog: 'edit', user: '7' })).toBe('?tab=users&page=2&dialog=edit&user=7')
  })

  it('removes keys with null, undefined and the empty string', () => {
    expect(patchSearch('?dialog=edit&user=7&q=x', { dialog: null, user: undefined, q: '' })).toBe('')
  })

  it('does not write a value equal to its default', () => {
    expect(patchSearch('?tab=users', { tab: 'general', page: '1' }, { tab: 'general', page: '1' })).toBe('')
    expect(patchSearch('', { page: '2' }, { page: '1' })).toBe('?page=2')
  })

  it('replaces an existing value', () => {
    expect(patchSearch('?month=2026-01', { month: '2026-02' })).toBe('?month=2026-02')
  })

  it('works on the result of an earlier patch, so two updates in a row both survive', () => {
    // Same as two setters in the same tick: the second one starts from the address the first one wrote.
    const afterFirst = patchSearch('?tab=users', { dialog: 'edit' })
    const afterSecond = patchSearch(afterFirst, { user: '7' })
    expect(afterSecond).toBe('?tab=users&dialog=edit&user=7')
  })

  it('encodes values', () => {
    expect(patchSearch('', { q: 'a b&c' })).toBe('?q=a+b%26c')
  })
})
