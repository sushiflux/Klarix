import { describe, expect, it } from 'vitest'
import { effectiveTwoFactorMethod, twoFactorMethods } from './twoFactorMethods'

describe('twoFactorMethods', () => {
  it('offers the passkey option only where passkeys work', () => {
    expect(twoFactorMethods(true)).toEqual(['totp', 'webauthn'])
    expect(twoFactorMethods(false)).toEqual(['totp'])
  })
})

describe('effectiveTwoFactorMethod', () => {
  it('follows the URL value where passkeys work', () => {
    expect(effectiveTwoFactorMethod('webauthn', true)).toBe('webauthn')
    expect(effectiveTwoFactorMethod('totp', true)).toBe('totp')
    expect(effectiveTwoFactorMethod('nonsense', true)).toBe('totp')
  })

  it('an old ?method=webauthn falls back to the app when passkeys are hidden (program)', () => {
    expect(effectiveTwoFactorMethod('webauthn', false)).toBe('totp')
  })
})
