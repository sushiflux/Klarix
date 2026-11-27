// Where the manual lives: the built HTML manual is part of the app (public/handbuch, served next to the app itself), so the link
// works on every installation without an internet connection.
//
// Anchor contract: `<MANUAL_BASE><lang>/index.html#<anchor>` with lang "de" | "en". The anchor is the `screen` key of the page's
// ScreenHints (dashboard, accounts, bank-setup, transactions, budget, goals, debts, categories, anomalies, countdown, account,
// admin); `start` is used on pages without hints. Every screen key needs an id in the manual in both languages; the test
// manualAnchors.test.ts checks that against the built files.
export const MANUAL_BASE: string | null = '/handbuch/'

/** Anchor of the manual's first page, used on pages without hints and by the intro tour. */
export const MANUAL_START_ANCHOR = 'start'

export function manualHref(screen: string | null, language: 'de' | 'en'): string | null {
  if (!MANUAL_BASE) return null
  return `${MANUAL_BASE}${language}/index.html#${screen ?? MANUAL_START_ANCHOR}`
}
