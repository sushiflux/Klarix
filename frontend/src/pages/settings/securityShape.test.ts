import { beforeEach, describe, expect, it, vi } from 'vitest'

const mem = new Map<string, string>()
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mem.get(k) ?? null,
  setItem: (k: string, v: string) => void mem.set(k, v),
  removeItem: (k: string) => void mem.delete(k),
})
const { readSecurityShape, writeSecurityShape } = await import('./securityShape')

beforeEach(() => mem.clear())

describe('security tab shape memory', () => {
  it('knows nothing before the first visit', () => {
    expect(readSecurityShape(1)).toEqual({ twofa: undefined, passkeys: undefined })
    expect(readSecurityShape(undefined)).toEqual({})
  })

  it('remembers each answer per user and merges partial writes', () => {
    writeSecurityShape(1, { twofa: true })
    writeSecurityShape(1, { passkeys: false })
    writeSecurityShape(2, { twofa: false })
    expect(readSecurityShape(1)).toEqual({ twofa: true, passkeys: false })
    expect(readSecurityShape(2)).toEqual({ twofa: false, passkeys: undefined })
  })

  it('ignores damaged storage', () => {
    mem.set('klarix_security_shape', '{not json')
    expect(readSecurityShape(1)).toEqual({ twofa: undefined, passkeys: undefined })
  })
})
