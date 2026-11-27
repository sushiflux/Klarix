import i18n from '../../i18n'
import { formatNumber } from '../../i18n/format'
import type { SyncRule } from '../../lib/rules'

// Live-validation rules for money, rate and date fields shared by the savings goals and the loans page.
// Messages come from the "rules" section of the given namespace (the page's own i18n file), so they follow the UI language.
// Limits are the real column limits of the database: amounts have 2 decimals, rates 3 (precision 18,2 and 6,3 in AppDbContext).

/** Parses a typed number with a comma or a point as decimal separator. Returns null when the text is not a number. */
export function parseDecimal(value: string): number | null {
  const v = value.trim()
  if (!/^-?(\d+([.,]\d*)?|[.,]\d+)$/.test(v)) return null
  const n = Number(v.replace(',', '.'))
  return Number.isFinite(n) ? n : null
}

/** A number as it is written into a text field in the active language (comma in German, point in English). */
export function toFieldText(n: number): string {
  const text = String(Math.round(n * 1000) / 1000)
  return i18n.language === 'de' ? text.replace('.', ',') : text
}

/** Largest amount the form accepts: far beyond any real balance, far below what a number can hold exactly. */
export const MAX_AMOUNT = 1_000_000_000_000
/** Largest rate the rate columns can store (precision 6,3). */
export const MAX_RATE = 999.999

const tr = (ns: string, key: string, opts?: Record<string, unknown>) => i18n.t(`rules.${key}`, { ns, ...opts }) as string
const num = (n: number, digits = 2) => formatNumber(n, { maximumFractionDigits: digits })

export interface AmountOptions {
  /** The value must be at least this (0 means "not negative"). */
  min?: number
  /** The value must be greater than this. A typed 0 is only unfinished (not red) because "0,5" starts with it. */
  greaterThan?: number
  max?: number
  decimals?: number
  integer?: boolean
}

/** A number field: not a number, too many decimals, too small or too large are red on every keystroke. Empty stays with `required()`. */
export function amountRule(ns: string, o: AmountOptions = {}): SyncRule {
  const decimals = o.integer ? 0 : (o.decimals ?? 2)
  return {
    id: 'amount',
    check: (value) => {
      if (value.trim() === '') return null
      const n = parseDecimal(value)
      if (n === null) return tr(ns, 'notNumber')
      if (o.integer && !Number.isInteger(n)) return tr(ns, 'integer')
      const frac = /[.,](\d*)$/.exec(value.trim())?.[1] ?? ''
      if (!o.integer && frac.length > decimals) return tr(ns, 'decimals', { count: decimals })
      if (o.min !== undefined && n < o.min) return o.min === 0 ? tr(ns, 'negative') : tr(ns, 'atLeast', { min: num(o.min, decimals) })
      if (o.greaterThan !== undefined && n <= o.greaterThan) {
        const text = o.greaterThan === 0 ? tr(ns, 'positive') : tr(ns, 'atLeast', { min: num(o.greaterThan, decimals) })
        return n === o.greaterThan ? { incomplete: text } : text
      }
      if (o.max !== undefined && n > o.max) return tr(ns, 'atMost', { max: num(o.max, decimals) })
      return null
    },
    reserve: () => [tr(ns, 'notNumber'), tr(ns, 'atMost', { max: num(MAX_AMOUNT) }), tr(ns, 'atLeast', { min: num(MAX_AMOUNT) })],
  }
}

export interface DateOptions {
  minYear?: number
  maxYear?: number
}

/**
 * A date field (value `YYYY-MM-DD` as the browser's date input delivers it). While a year is still being typed ("0002-..") the
 * value is only unfinished, never red; a year beyond the maximum is wrong and red.
 */
export function dateRule(ns: string, o: DateOptions = {}): SyncRule {
  const minYear = o.minYear ?? 1900
  const maxYear = o.maxYear ?? 9999
  return {
    id: 'date',
    check: (value) => {
      if (value === '') return null
      const m = /^(\d{4,6})-\d{2}-\d{2}$/.exec(value)
      if (!m) return tr(ns, 'notNumber')
      const year = Number(m[1])
      if (year < minYear) return { incomplete: tr(ns, 'yearTooSmall', { year, min: minYear }) }
      if (year > maxYear) return tr(ns, 'yearTooBig', { year, max: maxYear })
      return null
    },
    reserve: () => [tr(ns, 'yearTooSmall', { year: 275760, min: 1900 }), tr(ns, 'yearTooBig', { year: 275760, max: 9999 })],
  }
}
