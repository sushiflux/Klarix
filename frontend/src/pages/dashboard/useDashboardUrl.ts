import { useSearchParams } from 'react-router'
import { useUrlPatch } from '../../hooks/useUrlParams'

export const PERIOD_MONTHS = [1, 3, 6, 9, 12] as const
export type DashboardDialog = 'balance' | 'range' | 'categories' | 'subcategories' | 'income' | 'expense'
const DIALOGS: DashboardDialog[] = ['balance', 'range', 'categories', 'subcategories', 'income', 'expense']
const DATE = /^\d{4}-\d{2}-\d{2}$/

export interface DashboardUrl {
  /** Selected account (null = all accounts). */
  account: number | null
  /** Preset period from the URL (null = use the stored one). */
  months: number | null
  /** Individual period; takes precedence over `months`. */
  range: { from: string; to: string } | null
  dialog: DashboardDialog | null
  /** Parent category of the open breakdown dialog. */
  cat: number | null
  /** Changes several parameters in ONE navigation (a value of null removes the parameter). */
  patch: (changes: Record<string, string | null>) => void
}

/**
 * Everything the user can see or open on the dashboard lives in the query string, so F5 keeps the exact view:
 * ?account=3 &months=6 &from=2026-01-01&to=2026-03-31 &dialog=range|balance|categories|subcategories|income|expense &cat=12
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
  const from = params.get('from')
  const to = params.get('to')
  const dialogRaw = params.get('dialog') as DashboardDialog | null

  return {
    account: int('account'),
    months: monthsRaw !== null && (PERIOD_MONTHS as readonly number[]).includes(monthsRaw) ? monthsRaw : null,
    range: from && to && DATE.test(from) && DATE.test(to) && from <= to ? { from, to } : null,
    dialog: dialogRaw && DIALOGS.includes(dialogRaw) ? dialogRaw : null,
    cat: int('cat'),
    patch,
  }
}
