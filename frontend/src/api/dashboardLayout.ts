import api from './client'

// Stored values of the chart pickers. The names are persisted on the server (GET/PUT /dashboard/settings) and must stay as they are:
// 'bar' = bars, 'area' = line/area (trend) or polar area as a rose chart (categories), 'donut' = donut.
export type ChartVariant = 'bar' | 'area' | 'donut'

export interface StoredSettings {
  months?: number
  trendVariant?: ChartVariant
  catVariant?: ChartVariant
}

/** Accepts the stored names, plus 'polarArea' / 'polar' as aliases of the rose chart ('area'); anything else is ignored. */
export function normalizeVariant(v: unknown): ChartVariant | undefined {
  if (v === 'bar' || v === 'area' || v === 'donut') return v
  if (v === 'polarArea' || v === 'polar') return 'area'
  return undefined
}

async function readSettings(): Promise<StoredSettings> {
  const { data } = await api.get<string | StoredSettings | null>('/dashboard/settings')
  if (!data) return {}
  let raw: unknown = data
  if (typeof data === 'string') {
    try {
      raw = JSON.parse(data)
    } catch {
      return {}
    }
  }
  const s = (raw ?? {}) as Record<string, unknown>
  return {
    months: typeof s.months === 'number' ? s.months : undefined,
    trendVariant: normalizeVariant(s.trendVariant),
    catVariant: normalizeVariant(s.catVariant),
  }
}

async function writeSettings(patch: StoredSettings): Promise<void> {
  const current = await readSettings().catch(() => ({}))
  await api.put('/dashboard/settings', { ...current, ...patch })
}

/** One request for everything the dashboard stores: period and both chart variants. */
export const getSettings = (): Promise<StoredSettings> => readSettings()

export const getAnalyticsPeriod = async (): Promise<number | undefined> =>
  (await readSettings()).months

export const setAnalyticsPeriod = (months: number) => writeSettings({ months })

export const getChartVariants = async (): Promise<{ trendVariant?: ChartVariant; catVariant?: ChartVariant }> => {
  const s = await readSettings()
  return { trendVariant: s.trendVariant, catVariant: s.catVariant }
}

export const setChartVariants = (v: { trendVariant: ChartVariant; catVariant: ChartVariant }) =>
  writeSettings(v)
