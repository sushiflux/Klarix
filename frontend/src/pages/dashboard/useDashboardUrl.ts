import { useSearchParams } from 'react-router'
import { useUrlPatch } from '../../hooks/useUrlParams'

export const PERIOD_MONTHS = [1, 3, 6, 9, 12] as const
export type DashboardDialog = 'balance' | 'range' | 'income' | 'expense'
const DIALOGS: DashboardDialog[] = ['balance', 'range', 'income', 'expense']
const DATE = /^\d{4}-\d{2}-\d{2}$/

/** A day that exists, as YYYY-MM-DD: "2026-99-99" and "2026-02-31" have the right form only. */
function isDay(text: string | null): text is string {
  if (!text || !DATE.test(text)) return false
  const time = Date.parse(`${text}T00:00:00Z`)
  return !Number.isNaN(time) && new Date(time).toISOString().startsWith(text)
}

/** The individual period of the address; anything but two real days in order is ignored, like every other unknown value. */
export function parseRange(from: string | null, to: string | null): { from: string; to: string } | null {
  return isDay(from) && isDay(to) && from <= to ? { from, to } : null
}

export interface DashboardUrl {
  /** Preset period from the URL (null = use the stored one). */
  months: number | null
  /** Individual period; takes precedence over `months`. */
  range: { from: string; to: string } | null
  dialog: DashboardDialog | null
  /** Changes several parameters in ONE navigation (a value of null removes the parameter). */
  patch: (changes: Record<string, string | null>) => void
}

/**
 * The selected account (?account=<id> or ?account=all) is handled by the shared hook useAccountSelection.
 * Everything the user can see or open on the dashboard lives in the query string, so F5 keeps the exact view:
 * ?months=6 &from=2026-01-01&to=2026-03-31 &dialog=range|balance|income|expense
 * An unknown dialog is ignored, also the former category windows (?dialog=categories, ?dialog=subcategories&cat=12) of an old link.
 */
export function useDashboardUrl(): DashboardUrl {
  const [params] = useSearchParams()
  const patch = useUrlPatch()

  const int = (key: string) => {
    const raw = params.get(key)
    const n = raw && /^\d+$/.test(raw) ? Number(raw) : NaN
    return Number.isFinite(n) ? n : null
  }
  const monthsRaw = int('months')
  const dialogRaw = params.get('dialog') as DashboardDialog | null

  return {
    months: monthsRaw !== null && (PERIOD_MONTHS as readonly number[]).includes(monthsRaw) ? monthsRaw : null,
    range: parseRange(params.get('from'), params.get('to')),
    dialog: dialogRaw && DIALOGS.includes(dialogRaw) ? dialogRaw : null,
    patch,
  }
}
