import { formatNumber } from '../../i18n/format'

/** Euro amount without cents (tiles, targets). Follows the UI language. */
export const fmt = (n: number) => formatNumber(n, { style: 'currency', currency: 'EUR', maximumFractionDigits: 0 })

/** Euro amount with cents. */
export const fmtFull = (n: number) => formatNumber(n, { style: 'currency', currency: 'EUR', minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Percent value with the given number of decimals ("3,99 %"). */
export const fmtPercent = (n: number, digits = 2) =>
  `${formatNumber(n, { minimumFractionDigits: digits, maximumFractionDigits: digits })} %`
