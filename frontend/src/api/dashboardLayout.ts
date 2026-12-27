import api from './client'

// Stored values of the chart pickers. The names are persisted on the server (GET/PUT /dashboard/settings) and must stay as they are.
// 'bar' = bars, 'donut' = donut / share, 'area' = line/area (income and expenses) or polar area as a rose chart (categories).
// Income and expenses also have 'net' (difference per bucket) and 'saved' (running total), categories 'column' and 'line' (over time).
const TREND_VARIANTS = ['bar', 'area', 'net', 'saved', 'donut'] as const
const CAT_VARIANTS = ['bar', 'column', 'line', 'area', 'donut'] as const

export type TrendVariant = (typeof TREND_VARIANTS)[number]
export type CatVariant = (typeof CAT_VARIANTS)[number]

export interface StoredSettings {
  months?: number
  trendVariant?: TrendVariant
  catVariant?: CatVariant
}

// 'polarArea' / 'polar' are former names of the rose chart ('area'). Anything unknown is ignored, so the default applies.
function normalize<T extends string>(known: readonly T[], v: unknown): T | undefined {
  const name = v === 'polarArea' || v === 'polar' ? 'area' : v
  return known.find((k) => k === name)
}

export const normalizeTrendVariant = (v: unknown): TrendVariant | undefined => normalize(TREND_VARIANTS, v)
export const normalizeCatVariant = (v: unknown): CatVariant | undefined => normalize(CAT_VARIANTS, v)

/** Whole months within the limits of the server (DashboardController.MaxMonths). Anything else is ignored, so the default applies. */
export const normalizeMonths = (v: unknown): number | undefined =>
  typeof v === 'number' && Number.isInteger(v) && v >= 1 && v <= 120 ? v : undefined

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
    months: normalizeMonths(s.months),
    trendVariant: normalizeTrendVariant(s.trendVariant),
    catVariant: normalizeCatVariant(s.catVariant),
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

export const getChartVariants = async (): Promise<{ trendVariant?: TrendVariant; catVariant?: CatVariant }> => {
  const s = await readSettings()
  return { trendVariant: s.trendVariant, catVariant: s.catVariant }
}

export const setChartVariants = (v: { trendVariant: TrendVariant; catVariant: CatVariant }) =>
  writeSettings(v)
