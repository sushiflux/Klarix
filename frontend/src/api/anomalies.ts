import client from './client'

export interface Anomaly {
  type: 'CategorySpike' | 'SubscriptionPriceIncrease'
  /** Stable code (`category_spike_up`, `category_spike_down`, `subscription_price_increase`); absent on an older server, unknown future values possible. */
  kind?: string
  /** German fallback sentences of the server; the UI composes its own from the structured fields below. */
  title: string
  description: string
  oldAmount: number | null
  newAmount: number | null
  categoryId: number | null
  detectedAt: string
  categoryName?: string | null
  subscriptionName?: string | null
  /** Signed, one decimal; null when the old amount was 0. */
  percent?: number | null
  historyMonths?: number | null
  /** "yyyy-MM" of the month a category spike refers to. */
  period?: string | null
}

export const getAll = () =>
  client.get<Anomaly[]>('/anomalies').then(r => r.data)
