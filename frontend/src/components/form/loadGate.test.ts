import { describe, expect, it } from 'vitest'
import { formEditable, mergeLoaded, saveEnabled } from './loadGate'

describe('loadGate', () => {
  it('is not editable until the values are loaded', () => {
    expect(formEditable(false)).toBe(false)
    expect(formEditable(true)).toBe(true)
  })

  it('does not enable saving before the load has finished, nor while saving', () => {
    expect(saveEnabled(false, false)).toBe(false)
    expect(saveEnabled(false, true)).toBe(false)
    expect(saveEnabled(true, true)).toBe(false)
    expect(saveEnabled(true, false)).toBe(true)
  })

  it('takes over the loaded values into untouched fields', () => {
    const placeholder = { displayName: '', email: '' }
    expect(mergeLoaded(placeholder, placeholder, { displayName: 'Max', email: 'max@example.test' })).toEqual({ displayName: 'Max', email: 'max@example.test' })
  })

  it('never overwrites a field the user has already changed', () => {
    const placeholder = { displayName: '', email: '' }
    const typed = { displayName: 'Mo', email: '' }
    expect(mergeLoaded(typed, placeholder, { displayName: 'Max', email: 'max@example.test' })).toEqual({ displayName: 'Mo', email: 'max@example.test' })
  })
})
