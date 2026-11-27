import { beforeAll, describe, expect, it } from 'vitest'
import i18n from '../../i18n'
import { validate } from '../../lib/rules'
import { searchBanks } from '../../components/shared/bankData'
import { amountRule, bicRule, blzRule, finTsUrlRule, ibanRule, parseAmount } from './rules'
import { syncFailure } from './syncError'

beforeAll(async () => {
  await i18n.changeLanguage('de')
})

describe('FinTS URL rule', () => {
  const check = (v: string) => validate(v, [finTsUrlRule()])

  it('is calm while the start can still become https://', () => {
    for (const v of ['h', 'htt', 'https:', 'https:/', 'https://']) {
      expect(check(v).error, v).toBeNull()
      expect(check(v).incomplete, v).toBe(true)
    }
  })

  it('names what was found when the start is wrong', () => {
    expect(check('http://bank.de').error).toBe('Erlaubt ist nur https://, nicht „http://“.')
    expect(check('banking.bank.de').error).toBe('Die Adresse muss mit https:// beginnen (bisher: „banking.bank“).')
    expect(check('ftp://x').error).toContain('ftp://')
  })

  it('accepts an absolute https address with a host', () => {
    const v = check('https://banking.beispielbank.de/fints')
    expect(v.error).toBeNull()
    expect(v.incomplete).toBe(false)
  })

  it('rejects spaces', () => {
    expect(check('https://a b.de').error).toBe('Die Adresse enthält ein Leerzeichen.')
  })

  it('an empty value is left to the required rule', () => {
    expect(check('').error).toBeNull()
  })
})

describe('BLZ rule', () => {
  const check = (v: string) => validate(v, [blzRule()])
  it('needs exactly 8 digits', () => {
    expect(check('1203').incomplete).toBe(true)
    expect(check('12030000').error).toBeNull()
    expect(check('12030000').incomplete).toBe(false)
    expect(check('123456789').error).toBe('Zu lang: 9 von 8 Ziffern.')
    expect(check('12a').error).toBe('Die BLZ besteht nur aus Ziffern (gefunden: „a“).')
  })
})

describe('BIC rule', () => {
  const check = (v: string) => validate(v, [bicRule()])
  it('accepts 8 or 11 characters, flags a wrong character at once', () => {
    expect(check('BYLADEM1').error).toBeNull()
    expect(check('BYLADEM1').incomplete).toBe(false)
    expect(check('BYLADEM1001').incomplete).toBe(false)
    expect(check('BYLA').incomplete).toBe(true)
    expect(check('BYLADEM100').incomplete).toBe(true)
    expect(check('BY1A').error).toBe('Stelle 3 der BIC muss ein Buchstabe sein (gefunden: „1“).')
    expect(check('BYLADEM1001X').error).toBe('Zu lang: 12 von höchstens 11 Zeichen.')
  })
})

describe('IBAN rule', () => {
  const check = (v: string) => validate(v, [ibanRule()])
  it('verifies the check digits of a German IBAN, spaces ignored', () => {
    expect(check('DE89 3704 0044 0532 0130 00').error).toBeNull()
    expect(check('DE89 3704 0044 0532 0130 00').incomplete).toBe(false)
    expect(check('DE89370400440532013001').error).toBe('Die Prüfziffer stimmt nicht. Bitte vergleiche die IBAN noch einmal mit deinem Kontoauszug.')
  })
  it('is calm while a German IBAN is unfinished, red when too long', () => {
    expect(check('DE8937').incomplete).toBe(true)
    expect(check('DE89370400440532013000X').error).toBe('Eine deutsche IBAN hat 22 Zeichen (bisher 23).')
  })
  it('flags wrong characters at their position', () => {
    expect(check('1E').error).toBe('Eine IBAN beginnt mit zwei Buchstaben, z. B. DE (gefunden: „1“).')
    expect(check('DEAB').error).toBe('Die Stellen 3 und 4 der IBAN sind Ziffern (gefunden: „A“).')
    expect(check('DE89-').error).toBe('Die IBAN enthält nur Buchstaben und Ziffern (gefunden: „-“).')
  })
  it('other countries: structure only', () => {
    expect(check('FR1420041010050500013M02606').error).toBeNull()
    expect(check('FR14').incomplete).toBe(true)
  })
})

describe('amount rule', () => {
  const check = (v: string) => validate(v, [amountRule()])
  it('takes comma or point, flags a wrong character, stays calm on unfinished input', () => {
    expect(check('1234,56').error).toBeNull()
    expect(check('-12.5').error).toBeNull()
    expect(check('-').incomplete).toBe(true)
    expect(check('12x').error).toBe('Bitte eine Zahl eingeben, z. B. 1234,56 (gefunden: „x“).')
    expect(check('1,2,3').error).not.toBeNull()
  })
  it('parses what it accepts', () => {
    expect(parseAmount('1234,56')).toBe(1234.56)
    expect(parseAmount('')).toBe(0)
    expect(parseAmount('-0.5')).toBe(-0.5)
  })
})

describe('bank list search', () => {
  it('matches by name part and by BLZ start', () => {
    expect(searchBanks('dkb').map((b) => b.name)).toContain('DKB (Deutsche Kreditbank)')
    expect(searchBanks('1203').map((b) => b.blz)).toContain('12030000')
    expect(searchBanks('gibtesnicht')).toEqual([])
    expect(searchBanks('').length).toBe(21)
  })
})

describe('sync failure', () => {
  it('keeps the server message complete and picks up the error id', () => {
    const e = syncFailure('Unerwarteter Fehler beim Bank-Abruf (Fehler-ID 2b58bb35d8). Details stehen im Server-Log.', '/api/x')
    expect(e.code).toBe('bank.sync_failed')
    expect(e.message).toContain('Details stehen im Server-Log.')
    expect(e.errorId).toBe('2B58BB35D8')
  })
})
