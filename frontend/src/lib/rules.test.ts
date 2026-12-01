import { describe, expect, it } from 'vitest'
import i18n from '../i18n'
import type { AuthRules } from '../api/rules'
import { canonicalUsername, email, maxLength, minLength, oneTimeCode, passwordRules, required, sameAs, usernameRules, validate } from './rules'

const authRules: AuthRules = {
  password: { minLength: 8, maxLength: 128, requireUppercase: true, requireNumber: true },
  username: { minLength: 1, maxLength: 64, pattern: '^(?!.*[\\u115F\\u1160\\u3164\\uFFA0])[\\p{L}\\p{N}._@-]{1,64}$', patternFlags: 'u', patternMessage: 'Benutzername darf nur Buchstaben enthalten.' },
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

  it('username rules judge the canonical form (trim, then NFKC), like the server', () => {
    const rules = usernameRules({ ...authRules, username: { ...authRules.username, normalization: 'NFKC' } })
    // decomposed umlaut: "u" + combining diaeresis (2 code points) is the plain letter after NFKC
    const decomposed = 'Müller'
    expect(validate(decomposed, rules).error).toBeNull()
    // fullwidth letters and a fullwidth at sign / full stop become plain ASCII
    expect(validate('ｐｔ-bert', rules).error).toBeNull()
    expect(validate('mia＠example．org', rules).error).toBeNull()
    // surrounding spaces are trimmed away by the server, so they are no problem here either
    expect(validate('  max.muster  ', rules).error).toBeNull()
    // still refused after normalizing: a space inside, a hyphen look-alike (U+2010)
    expect(validate('max muster', rules).ruleId).toBe('usernamePattern')
    expect(validate('max‐muster', rules).ruleId).toBe('usernamePattern')
  })

  it('username pattern refuses the invisible Hangul filler letters, also after NFKC (pentest N1)', () => {
    const rules = usernameRules({ ...authRules, username: { ...authRules.username, normalization: 'NFKC' } })
    // U+115F, U+1160, U+3164 and U+FFA0 are letters that render as nothing; U+3164 and U+FFA0 fold to U+1160 under NFKC
    for (const code of [0x115f, 0x1160, 0x3164, 0xffa0]) {
      const filler = String.fromCodePoint(code)
      expect(validate(filler, rules).ruleId).toBe('usernamePattern')
      expect(validate('0815' + filler, rules).ruleId).toBe('usernamePattern')
      expect(validate(filler + 'pt-anna', rules).ruleId).toBe('usernamePattern')
    }
    // ordinary names, also with foreign digits, are not the client's business (the server judges scripts)
    expect(validate('0815', rules).error).toBeNull()
    expect(validate('pt-anna', rules).error).toBeNull()
    expect(validate(String.fromCodePoint(0x627, 0x62d, 0x645, 0x62f, 0x661), rules).error).toBeNull()
  })

  it('username length counts the canonical form', () => {
    const rules = usernameRules({ ...authRules, username: { ...authRules.username, maxLength: 5 } })
    // 5 fullwidth letters are 5 characters; the circled-kg sign expands to two letters (3 + 2 = 5 still fits, 3 + 3 does not)
    expect(validate('ａｂｃｄｅ', rules).error).toBeNull()
    expect(validate('abc㎏', rules).error).toBeNull()
    expect(validate('abc㎏㎏', rules).error).not.toBeNull()
    // decomposed: 4 letters + 1 combining mark = 6 code points raw, 4 after NFKC
    expect(validate('Müll', rules).error).toBeNull()
  })

  it('canonicalUsername trims and applies NFKC', () => {
    expect(canonicalUsername('  Müller ')).toBe('Müller')
    expect(canonicalUsername('ｐｔ-bert')).toBe('pt-bert')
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
