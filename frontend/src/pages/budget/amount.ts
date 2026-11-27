import type { SyncRule } from '../../lib/rules'
import { formatNumber } from '../../i18n/format'

/** The server stores amounts as decimal(18,2): at most 16 digits before the separator and 2 after it. */
const MAX_INTEGER_DIGITS = 16

export interface AmountMessages {
  /** Not a plain amount: letters, a minus sign, two separators, a thousands dot. */
  format: string
  /** More than two digits after the separator. */
  decimals: string
  /** More digits before the separator than the server stores. */
  tooBig: string
}

/**
 * Live rule for an amount typed as text: digits and ONE comma or dot, at most two decimals, never negative.
 * A "1.000" with a thousands dot is refused with a clear message instead of being read as 1.0, which would silently plan 1 € instead of 1000 €.
 * An unfinished value (",5") is not red, a wrong character is.
 */
export const amountRule = (messages: AmountMessages): SyncRule => ({
  id: 'amount',
  check: (v) => {
    const s = v.trim()
    if (s === '') return null
    if (!/^[\d.,]*$/.test(s)) return messages.format
    const parts = s.split(/[.,]/)
    if (parts.length > 2) return messages.format
    const [whole, fraction] = parts
    if (whole.length > MAX_INTEGER_DIGITS) return messages.tooBig
    if (fraction !== undefined && fraction.length > 2) return messages.decimals
    if (whole === '') return { incomplete: messages.format }
    return null
  },
  reserve: () => [messages.format, messages.decimals, messages.tooBig],
})

/** The number behind a text that satisfies `amountRule`, or null while it does not. */
export function parseAmount(input: string): number | null {
  const s = input.trim().replace(',', '.')
  if (!/^\d+(\.\d{0,2})?$/.test(s)) return null
  return parseFloat(s)
}

/** Text for the input of an existing amount, with the decimal separator of the UI language. */
export function amountToInput(n: number, decimalComma: boolean): string {
  const s = String(n)
  return decimalComma ? s.replace('.', ',') : s
}

/** Whole euros without decimals, otherwise exactly two. */
export const money = (n: number) =>
  formatNumber(n, { style: 'currency', currency: 'EUR', minimumFractionDigits: Number.isInteger(n) ? 0 : 2, maximumFractionDigits: Number.isInteger(n) ? 0 : 2 })
