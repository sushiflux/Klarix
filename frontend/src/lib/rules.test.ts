import { describe, expect, it } from 'vitest'
import i18n from '../i18n'
import type { AuthRules } from '../api/rules'
import { email, maxLength, minLength, oneTimeCode, passwordRules, required, sameAs, usernameRules, validate } from './rules'

const authRules: AuthRules = {
  password: { minLength: 8, maxLength: 128, requireUppercase: true, requireNumber: true },
  username: { minLength: 1, maxLength: 64, pattern: '^[\\p{L}\\p{N}._@-]{1,64}$', patternFlags: 'u', patternMessage: 'Benutzername darf nur Buchstaben enthalten.' },
  displayName: { maxLength: 100 }, email: { maxLength: 254 }, name: { maxLength: 200 }, text: { maxLength: 2000 }, maxIdsPerRequest: 1000,
}

describe('rules (German UI)', () => {
  it('uses German messages', async () => {
    await i18n.changeLanguage('de')
    expect(validate('abc', [minLength(8)]).error).toBe('Zu kurz: 3 von mindestens 8 Zeichen.')
  })

  it('required only fails for empty values, other rules skip empty', () => {
    expect(validate('', [required()]).ruleId).toBe('required')
    expect(validate('', [minLength(8), maxLength(3), email()]).error).toBeNull()
    expect(validate('   ', [required()]).error).not.toBeNull()
  })

  it('counts characters, not UTF-16 units', () => {
    expect(validate('😀😀', [maxLength(2)]).error).toBeNull()
    expect(validate('😀😀😀', [maxLength(2)]).error).not.toBeNull()
  })

  it('password rules come from the server values', () => {
    const rules = passwordRules(authRules)
    expect(validate('short1A', rules).error).toContain('7 von mindestens 8')
    expect(validate('longenough1', rules).ruleId).toBe('passwordUppercase')
    expect(validate('Longenough', rules).ruleId).toBe('passwordNumber')
    expect(validate('Longenough1', rules)).toMatchObject({ error: null, incomplete: false })
    // without the server rules only "required" is certain
    expect(validate('x', passwordRules(undefined)).error).toBeNull()
  })

  it('username pattern is the server pattern with its flags', () => {
    const rules = usernameRules(authRules)
    expect(validate('Max.Muster', rules).error).toBeNull()
    expect(validate('Müller', rules).error).toBeNull()
    expect(validate('max muster', rules).error).toBe('Benutzername darf nur Buchstaben enthalten.')
  })

  it('repeat field: red once it can no longer match, calm while it is a prefix', () => {
    // a random original per run (hex digits only, so the character 'x' never matches)
    const original = 'Pw' + crypto.randomUUID().replaceAll('-', '').slice(0, 10)
    const prefix = original.slice(0, 3)
    const rule = sameAs(() => original)
    expect(validate(prefix, [rule])).toMatchObject({ error: null, incomplete: true })
    expect(validate(original.slice(0, 2) + 'x', [rule]).error).not.toBeNull()
    expect(validate(original, [rule])).toMatchObject({ error: null, incomplete: false })
    expect(validate(original + '4', [rule]).error).not.toBeNull()
  })

  it('repeat field is re-checked when the original changes', () => {
    let original = 'abc'
    const rule = sameAs(() => original)
    expect(validate('abc', [rule]).error).toBeNull()
    original = 'abd'
    expect(validate('abc', [rule]).error).not.toBeNull()
  })

  it('empty repeat of a filled original is unfinished, not red', () => {
    expect(validate('', [sameAs(() => 'abc')])).toMatchObject({ error: null, incomplete: true })
  })

  it('one-time code: wrong character is red, unfinished is not, spaces are ignored', () => {
    const rule = oneTimeCode(6)
    expect(validate('12a', [rule]).error).not.toBeNull()
    expect(validate('123', [rule])).toMatchObject({ error: null, incomplete: true })
    expect(validate('123 456', [rule])).toMatchObject({ error: null, incomplete: false })
    expect(validate('1234567', [rule]).error).not.toBeNull()
  })

  it('email: unfinished is not red, impossible is', () => {
    expect(validate('max@', [email()])).toMatchObject({ error: null, incomplete: true })
    expect(validate('max@@x.de', [email()]).error).not.toBeNull()
    expect(validate('max muster@x.de', [email()]).error).not.toBeNull()
    expect(validate('max@example.com', [email()])).toMatchObject({ error: null, incomplete: false })
  })

  it('an error beats an unfinished state', () => {
    const v = validate('123', [oneTimeCode(6), minLength(8)])
    expect(v.error).toContain('Zu kurz')
  })
})

describe('rules (English UI)', () => {
  it('follows the language', async () => {
    await i18n.changeLanguage('en')
    expect(validate('abc', [minLength(8)]).error).toBe('Too short: 3 of at least 8 characters.')
    await i18n.changeLanguage('de')
  })
})
