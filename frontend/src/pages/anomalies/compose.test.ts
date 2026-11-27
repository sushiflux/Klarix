import { describe, expect, it } from 'vitest'
import type { Anomaly } from '../../api/anomalies'
import { composeAnomaly, type ComposeDeps } from './compose'

const deps: ComposeDeps = {
  // Echoes the key and the values so the test sees what the page would hand to i18next
  t: (key, options) => `${key}|${Object.entries(options ?? {}).map(([k, v]) => `${k}=${v}`).join(',')}`,
  money: (n) => `${n} EUR`,
  percent: (n) => `${n}%`,
  month: (p) => `M(${p})`,
}

const base: Anomaly = {
  type: 'CategorySpike', kind: 'category_spike_up', title: 'T-server', description: 'D-server', oldAmount: 100, newAmount: 150,
  categoryId: 1, detectedAt: '2026-11-26T00:00:00', categoryName: 'Food', subscriptionName: null, percent: 50, historyMonths: 6, period: '2026-11',
}

describe('composeAnomaly', () => {
  it('composes a category spike from the structured fields', () => {
    const r = composeAnomaly(base, deps)
    expect(r.title).toBe('kinds.category_spike_up.title|name=Food,oldAmount=100 EUR,newAmount=150 EUR,historyMonths=6,period=M(2026-11),percent=50%')
    expect(r.description).toContain('kinds.category_spike_up.description|')
  })

  it('shows a negative percent without a sign for a spike down', () => {
    const r = composeAnomaly({ ...base, kind: 'category_spike_down', percent: -40 }, deps)
    expect(r.title).toContain('category_spike_down')
    expect(r.title).toContain('percent=40%')
  })

  it('uses the variant without a percentage when the old amount was 0', () => {
    const r = composeAnomaly({ ...base, percent: null, oldAmount: 0 }, deps)
    expect(r.title.startsWith('kinds.category_spike_up_nopercent.title|')).toBe(true)
    expect(r.title).not.toContain('percent=')
  })

  it('composes a price increase with the subscription name', () => {
    const r = composeAnomaly({ ...base, type: 'SubscriptionPriceIncrease', kind: 'subscription_price_increase', categoryName: null, subscriptionName: 'Netflix', percent: 38.5, historyMonths: null, period: null }, deps)
    expect(r.title).toBe('kinds.subscription_price_increase.title|name=Netflix,oldAmount=100 EUR,newAmount=150 EUR,percent=38.5%')
  })

  it('falls back to the server text for an unknown kind', () => {
    expect(composeAnomaly({ ...base, kind: 'something_new' }, deps)).toEqual({ title: 'T-server', description: 'D-server' })
  })

  it('falls back when the old server answers without kind or the needed fields are missing', () => {
    expect(composeAnomaly({ ...base, kind: undefined }, deps).title).toBe('T-server')
    expect(composeAnomaly({ ...base, categoryName: null }, deps).title).toBe('T-server')
    expect(composeAnomaly({ ...base, period: null }, deps).title).toBe('T-server')
    expect(composeAnomaly({ ...base, newAmount: null }, deps).title).toBe('T-server')
  })
})
