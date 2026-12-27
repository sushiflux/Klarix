import type { CategoryTrend } from '../../api/dashboard'

// Pure calculations behind the chart views. Everything is added up in cents, so no binary fraction can creep into a figure.

export const toCents = (n: number) => Math.round(n * 100)

/** Income minus expenses of every bucket. */
export const differences = (points: { income: number; expenses: number }[]): number[] =>
  points.map((p) => (toCents(p.income) - toCents(p.expenses)) / 100)

/** Running total from 0: entry i is the sum of the values 0..i. */
export function runningTotal(values: number[]): number[] {
  let sum = 0
  return values.map((v) => (sum += toCents(v)) / 100)
}

/** Lines shown on their own; everything smaller is added up in one more line. */
export const LINE_LIMIT = 8

export interface CategoryLine {
  /** Category id as text, or "others". */
  key: string
  /** Empty for the summed-up rest: its name comes from the translation. */
  name: string
  parent?: string
  /** Colour of the category; absent for the rest (neutral colour of the theme). */
  color?: string
  amounts: number[]
  total: number
}

export interface CategoryLines {
  labels: string[]
  lines: CategoryLine[]
}

/**
 * The `limit` largest categories of the period, the others summed up per bucket in one last line (left out when there are none).
 * Null when the server did not send the data.
 */
export function categoryLines(trend: CategoryTrend | undefined, limit = LINE_LIMIT): CategoryLines | null {
  if (!trend || !Array.isArray(trend.labels) || !Array.isArray(trend.series)) return null
  const labels = trend.labels
  const sorted = trend.series
    .map((s) => {
      const cents = labels.map((_, i) => toCents(s.amounts?.[i] ?? 0))
      return { source: s, cents, total: cents.reduce((a, b) => a + b, 0) }
    })
    .sort((a, b) => b.total - a.total || a.source.id - b.source.id)

  const lines: CategoryLine[] = sorted.slice(0, limit).map(({ source, cents, total }) => ({
    key: String(source.id),
    name: source.name,
    parent: source.parentName ?? undefined,
    color: source.color,
    amounts: cents.map((c) => c / 100),
    total: total / 100,
  }))

  const rest = sorted.slice(limit)
  if (rest.length > 0) {
    const cents = labels.map((_, i) => rest.reduce((sum, r) => sum + r.cents[i], 0))
    lines.push({ key: 'others', name: '', amounts: cents.map((c) => c / 100), total: cents.reduce((a, b) => a + b, 0) / 100 })
  }
  return { labels, lines }
}

/** Names that two lines share (sub-categories of different main categories): those need the main category next to them. */
export function sharedNames(lines: CategoryLine[]): Set<string> {
  const seen = new Set<string>()
  const shared = new Set<string>()
  for (const l of lines) (seen.has(l.name) ? shared : seen).add(l.name)
  return shared
}

export interface Axis {
  min: number
  max: number
  interval: number
}

/**
 * Round value axis around zero that leaves room for the figures beyond the longest bars: `room` is the height of such a figure
 * as a share of the plot height.
 */
export function axisAroundZero(values: number[], room: number): Axis {
  const low = Math.min(0, ...values)
  const high = Math.max(0, ...values)
  const pad = (high - low || 1) * room
  const from = low < 0 ? low - pad : 0
  const to = high > 0 || low === 0 ? (high || 1) + pad : 0
  const raw = (to - from) / 6
  const magnitude = 10 ** Math.floor(Math.log10(raw))
  const interval = magnitude * ([1, 2, 2.5, 5, 10].find((m) => m * magnitude >= raw) ?? 10)
  return { min: Math.floor(from / interval) * interval, max: Math.ceil(to / interval) * interval, interval }
}
