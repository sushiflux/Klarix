import type { Anomaly } from '../../api/anomalies'

/** Kinds the UI can compose itself; anything else shows the server's fallback text. */
export const KNOWN_KINDS = ['category_spike_up', 'category_spike_down', 'subscription_price_increase'] as const
export type AnomalyKind = (typeof KNOWN_KINDS)[number]

export interface ComposeDeps {
  /** i18next `t` of the `anomalies` namespace. */
  t: (key: string, options?: Record<string, string | number>) => string
  money: (n: number) => string
  /** Percent with at most one decimal, never signed. */
  percent: (n: number) => string
  /** "yyyy-MM" as month and year in the UI language. */
  month: (period: string) => string
}

const isKnown = (kind: string | null | undefined): kind is AnomalyKind => (KNOWN_KINDS as readonly string[]).includes(kind ?? '')

/**
 * Title and description in the UI language, composed from the structured fields of the server. The server's own German sentences are the
 * fallback: an unknown kind, or a known kind whose fields needed for the sentence are missing, shows them unchanged.
 */
export function composeAnomaly(a: Anomaly, deps: ComposeDeps): { title: string; description: string } {
  const fallback = { title: a.title, description: a.description }
  // An older server leaves the structured fields out entirely (undefined), a newer one sends null: both mean "not set"
  const { kind } = a
  const percent = a.percent ?? null
  if (!isKnown(kind) || a.oldAmount === null || a.newAmount === null) return fallback
  const name = kind === 'subscription_price_increase' ? a.subscriptionName : a.categoryName
  if (!name) return fallback

  const values: Record<string, string | number> = {
    name,
    oldAmount: deps.money(a.oldAmount),
    newAmount: deps.money(a.newAmount),
  }
  if (kind === 'subscription_price_increase') {
    if (percent === null) return fallback
    values.percent = deps.percent(percent)
  } else {
    const historyMonths = a.historyMonths ?? null
    const period = a.period ?? null
    if (historyMonths === null || period === null) return fallback
    values.historyMonths = historyMonths
    values.period = deps.month(period)
    // "percent" is null when the old amount was 0; the sentence then has its own variant without a percentage
    if (percent !== null) values.percent = deps.percent(Math.abs(percent))
  }
  const variant = kind !== 'subscription_price_increase' && percent === null ? `${kind}_nopercent` : kind
  return {
    title: deps.t(`kinds.${variant}.title`, values),
    description: deps.t(`kinds.${variant}.description`, values),
  }
}
