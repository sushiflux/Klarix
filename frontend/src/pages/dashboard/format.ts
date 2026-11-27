import { formatDate, formatNumber } from '../../i18n/format'

// All amounts are euros; the number format follows the active UI language (de: 1.234,56 €, en: €1,234.56).
export const money = (n: number) => formatNumber(n, { style: 'currency', currency: 'EUR', minimumFractionDigits: 2, maximumFractionDigits: 2 })
export const moneyRounded = (n: number) => formatNumber(n, { style: 'currency', currency: 'EUR', maximumFractionDigits: 0 })
/** A share (0..1) as a percentage, e.g. 0.456 -> "46 %" (de) / "46%" (en). */
export const percent = (share: number, digits = 0) => formatNumber(share, { style: 'percent', maximumFractionDigits: digits })
/** "+12,00 €" / "−12,00 €" (real minus sign). */
export const signedMoney = (n: number) => `${n >= 0 ? '+' : '−'}${money(Math.abs(n))}`
export const shortDate = (s: string) => formatDate(s, { day: '2-digit', month: 'short' })
export const longDate = (s: string | Date) => formatDate(s, { dateStyle: 'medium' })
export const monthYear = (d: Date) => formatDate(d, { month: 'long', year: 'numeric' })
export const fullDate = (d: Date) => formatDate(d, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })

export type DayPart = 'morning' | 'day' | 'evening'
export const dayPart = (hour: number): DayPart => (hour < 12 ? 'morning' : hour < 17 ? 'day' : 'evening')

/** Number formats bound to one UI language, for code that builds output once per language (chart options, tooltips). */
export interface Formatters {
  money: (n: number) => string
  moneyRounded: (n: number) => string
  percent: (share: number, digits?: number) => string
}
export function makeFormatters(language: string): Formatters {
  const locale = language === 'de' ? 'de-DE' : 'en-GB'
  const cents = new Intl.NumberFormat(locale, { style: 'currency', currency: 'EUR', minimumFractionDigits: 2, maximumFractionDigits: 2 })
  const rounded = new Intl.NumberFormat(locale, { style: 'currency', currency: 'EUR', maximumFractionDigits: 0 })
  return {
    money: (n) => cents.format(n),
    moneyRounded: (n) => rounded.format(n),
    percent: (share, digits = 0) => new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: digits }).format(share),
  }
}
