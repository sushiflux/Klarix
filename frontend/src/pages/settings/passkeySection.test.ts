import { describe, expect, it } from 'vitest'
import { passkeySectionView } from './passkeySection'

const base = { passkeysAvailable: false, twoFactorAnswered: true, count: null, loadFailed: false, shape: {} }

describe('passkeySectionView in the Windows program', () => {
  it('stays hidden while the list loads', () => {
    expect(passkeySectionView(base)).toBe('hidden')
    // even when an earlier visit saw passkeys: the section is the last block, so waiting moves nothing
    expect(passkeySectionView({ ...base, shape: { twofa: true, passkeys: true } })).toBe('hidden')
  })

  it('stays hidden when no passkey is stored', () => {
    expect(passkeySectionView({ ...base, count: 0 })).toBe('hidden')
  })

  it('offers removal only when passkeys are stored', () => {
    expect(passkeySectionView({ ...base, count: 2 })).toBe('removeOnly')
  })

  it('shows the section with the error when the list cannot be loaded', () => {
    expect(passkeySectionView({ ...base, loadFailed: true })).toBe('removeOnly')
  })

  it('does not wait for the two-factor status', () => {
    expect(passkeySectionView({ ...base, twoFactorAnswered: false, count: 1 })).toBe('removeOnly')
  })
})

describe('passkeySectionView on the server', () => {
  const server = { ...base, passkeysAvailable: true }

  it('waits for both answers on a first visit', () => {
    expect(passkeySectionView({ ...server, twoFactorAnswered: false, count: 0 })).toBe('hidden')
    expect(passkeySectionView({ ...server, count: null })).toBe('hidden')
  })

  it('shows the full section once both answers are in, also when the list is empty', () => {
    expect(passkeySectionView({ ...server, count: 0 })).toBe('full')
    expect(passkeySectionView({ ...server, loadFailed: true })).toBe('full')
  })

  it('shows the full section at once when the earlier visit remembered both answers', () => {
    expect(passkeySectionView({ ...server, twoFactorAnswered: false, shape: { twofa: false, passkeys: false } })).toBe('full')
    expect(passkeySectionView({ ...server, twoFactorAnswered: false, shape: { twofa: true } })).toBe('hidden')
  })
})
