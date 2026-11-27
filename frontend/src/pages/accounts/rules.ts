import i18n from '../../i18n'
import type { SyncRule } from '../../lib/rules'

// Field rules of the account and bank forms. Messages state the rule with the current state and follow the UI language.
// The client is never stricter than what a bank can use: structure checks only, the server checks everything again.

const t = (key: string, opts?: Record<string, unknown>, ns = 'bank') => i18n.t(key, { ns, ...opts }) as string

const firstBad = (s: string, ok: (c: string, i: number) => boolean): number => {
  for (let i = 0; i < s.length; i++) if (!ok(s[i], i)) return i
  return -1
}

/** Bank code: eight digits. Fewer digits are "unfinished" (calm, but not sendable), a wrong character is red. */
export const blzRule = (): SyncRule => ({
  id: 'blz',
  check: (v) => {
    if (v === '') return null
    const bad = firstBad(v, (c) => c >= '0' && c <= '9')
    if (bad >= 0) return t('rules.blzDigits', { char: v[bad] })
    if (v.length > 8) return t('rules.blzTooLong', { count: v.length })
    return v.length < 8 ? { incomplete: t('rules.blzShort', { count: v.length }) } : null
  },
  reserve: () => [t('rules.blzDigits', { char: 'x' }), t('rules.blzTooLong', { count: 99 })],
})

const isLetter = (c: string) => c >= 'A' && c <= 'Z'
const isAlnum = (c: string) => isLetter(c) || (c >= '0' && c <= '9')

/** BIC (optional): 8 or 11 characters, bank and country part are letters. The input is upper-cased by the caller. */
export const bicRule = (): SyncRule => ({
  id: 'bic',
  check: (v) => {
    if (v === '') return null
    const bad = firstBad(v, (c) => isAlnum(c))
    if (bad >= 0) return t('rules.bicAlnum', { char: v[bad] })
    const badLetter = firstBad(v.slice(0, 6), (c) => isLetter(c))
    if (badLetter >= 0) return t('rules.bicLetter', { pos: badLetter + 1, char: v[badLetter] })
    if (v.length > 11) return t('rules.bicTooLong', { count: v.length })
    return v.length === 8 || v.length === 11 ? null : { incomplete: t('rules.bicShort', { count: v.length }) }
  },
  reserve: () => [t('rules.bicLetter', { pos: 9, char: 'x' }), t('rules.bicAlnum', { char: 'x' })],
})

// ISO 7064 mod 97-10 over the rearranged IBAN
const ibanChecksumOk = (iban: string): boolean => {
  const r = iban.slice(4) + iban.slice(0, 4)
  let rem = 0
  for (const ch of r) {
    const v = isLetter(ch) ? ch.charCodeAt(0) - 55 : Number(ch)
    rem = (v > 9 ? rem * 100 + v : rem * 10 + v) % 97
  }
  return rem === 1
}

/** IBAN: structure for every country, exact length and check digits for German IBANs. Spaces (display grouping) are ignored. */
export const ibanRule = (): SyncRule => ({
  id: 'iban',
  check: (v) => {
    const s = v.replace(/\s+/g, '').toUpperCase()
    if (s === '') return null
    const badChar = firstBad(s, (c) => isAlnum(c))
    if (badChar >= 0) return t('rules.ibanChars', { char: s[badChar] })
    for (const i of [0, 1]) if (s.length > i && !isLetter(s[i])) return t('rules.ibanCountry', { char: s[i] })
    for (const i of [2, 3]) if (s.length > i && !(s[i] >= '0' && s[i] <= '9')) return t('rules.ibanCheckDigits', { char: s[i] })
    if (s.length > 34) return t('rules.ibanTooLong', { count: s.length })
    if (s.startsWith('DE')) {
      if (s.length > 22) return t('rules.ibanLengthDe', { count: s.length })
      if (s.length < 22) return { incomplete: t('rules.ibanLengthDe', { count: s.length }) }
      return ibanChecksumOk(s) ? null : t('rules.ibanChecksum')
    }
    return s.length < 15 ? { incomplete: t('rules.ibanShort', { count: s.length }) } : null
  },
  reserve: () => [t('rules.ibanChecksum'), t('rules.ibanCheckDigits', { char: 'x' }), t('rules.ibanCountry', { char: 'x' })],
})

const SCHEME = /^([a-z][a-z0-9+.-]*:\/\/)/i

/**
 * FinTS URL: an absolute https address with a host (what the server accepts). While the start can still become "https://" it is
 * only unfinished; a wrong start is red and says what was found.
 */
export const finTsUrlRule = (): SyncRule => ({
  id: 'finTsUrl',
  check: (v) => {
    if (v === '') return null
    if (/\s/.test(v)) return t('rules.urlSpace')
    const lower = v.toLowerCase()
    if (lower.length < 8 && 'https://'.startsWith(lower)) return { incomplete: t('rules.urlHttps', { start: v }) }
    if (!lower.startsWith('https://')) {
      const scheme = SCHEME.exec(v)?.[1]
      return scheme ? t('rules.urlScheme', { scheme }) : t('rules.urlHttps', { start: v.slice(0, 12) })
    }
    try {
      return new URL(v).hostname ? null : { incomplete: t('rules.urlHost') }
    } catch {
      return lower === 'https://' ? { incomplete: t('rules.urlHost') } : t('rules.urlInvalid', { start: v.slice(0, 12) })
    }
  },
  reserve: () => [t('rules.urlHttps', { start: 'xxxxxxxxxxxx' }), t('rules.urlScheme', { scheme: 'xxxxxx://' })],
})

/** Amount with a decimal comma or point (no thousands separators). Unfinished input such as "-" is calm. */
export const amountRule = (): SyncRule => ({
  id: 'amount',
  check: (v) => {
    const s = v.trim()
    if (s === '') return null
    for (let i = 0; i < s.length; i++) {
      if (!/^[+-]?\d*[.,]?\d*$/.test(s.slice(0, i + 1))) return t('edit.rules.amountChar', { char: s[i] }, 'accounts')
    }
    return /\d/.test(s) ? null : { incomplete: t('edit.rules.amountIncomplete', undefined, 'accounts') }
  },
  reserve: () => [t('edit.rules.amountChar', { char: 'x' }, 'accounts')],
})

/** Parses what `amountRule` accepts; an empty or unusable input counts as 0. */
export const parseAmount = (s: string): number => {
  const n = Number(s.trim().replace(',', '.'))
  return Number.isFinite(n) ? n : 0
}
