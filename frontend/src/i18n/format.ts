import { currentLanguage } from './index'

const locale = () => (currentLanguage() === 'de' ? 'de-DE' : 'en-GB')

export const formatDate = (date: Date | string | number, opts: Intl.DateTimeFormatOptions = { dateStyle: 'medium' }) =>
  new Intl.DateTimeFormat(locale(), opts).format(new Date(date))

export const formatDateTime = (date: Date | string | number) =>
  new Intl.DateTimeFormat(locale(), { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(date))

export const formatNumber = (n: number, opts?: Intl.NumberFormatOptions) =>
  new Intl.NumberFormat(locale(), opts).format(n)
