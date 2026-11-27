import { useCallback, useEffect, useState } from 'react'
import { get as getDashboard, type DashboardData } from '../../api/dashboard'
import { getAll as getAccounts, type AccountSummary } from '../../api/accounts'
import { getAll as getBankConnections, type BankConnection } from '../../api/bankConnections'
import { getAll as getDebts, type Debt } from '../../api/debts'
import { getSettings, type StoredSettings } from '../../api/dashboardLayout'

export interface DashboardBase {
  accounts: AccountSummary[]
  debts: Debt[]
  banks: BankConnection[]
  settings: StoredSettings
}

interface BaseState {
  load: string
  value: DashboardBase
  /** First failure of the parts; the page shows what did load and the error with a retry. */
  error: unknown
}

/**
 * Accounts, debts, bank connections and the stored dashboard settings, loaded once (and again after `reload()`).
 * `loading` is only true until the first answer; a reload keeps the old values on screen.
 */
export function useDashboardBase(mock: boolean) {
  const [nonce, setNonce] = useState(0)
  const [state, setState] = useState<BaseState | null>(null)
  const load = `${nonce}:${mock}`

  useEffect(() => {
    let alive = true
    const parts = mock
      ? [getSettings(), Promise.resolve([]), Promise.resolve([]), Promise.resolve([])]
      : [getSettings(), getAccounts(), getDebts(), getBankConnections()]
    Promise.allSettled(parts).then((results) => {
      if (!alive) return
      const ok = <T,>(i: number, fallback: T): T => (results[i].status === 'fulfilled' ? ((results[i] as PromiseFulfilledResult<T>).value ?? fallback) : fallback)
      const failed = results.find((r) => r.status === 'rejected') as PromiseRejectedResult | undefined
      setState({
        load,
        error: failed?.reason ?? null,
        value: {
          settings: ok<StoredSettings>(0, {}),
          accounts: ok<AccountSummary[]>(1, []),
          debts: ok<Debt[]>(2, []),
          banks: ok<BankConnection[]>(3, []),
        },
      })
    })
    return () => {
      alive = false
    }
  }, [load, mock])

  const reload = useCallback(() => setNonce((n) => n + 1), [])
  return { base: state?.value ?? null, error: state?.error ?? null, loading: state === null, reload }
}

export interface DashboardQuery {
  accountId: number | null
  months: number
  range: { from: string; to: string } | null
}

const queryKey = (q: DashboardQuery, nonce: number) => JSON.stringify([q.accountId, q.months, q.range, nonce])

interface DataState {
  key: string
  data?: DashboardData
  error?: unknown
}

/**
 * The figures of the dashboard for the selected account and period. `query` is null until the stored period is known (or in mock mode).
 * While a new answer is on its way the previous one stays on screen (`refreshing`), so nothing jumps.
 */
export function useDashboardData(query: DashboardQuery | null) {
  const [nonce, setNonce] = useState(0)
  const [state, setState] = useState<DataState | null>(null)
  const accountId = query?.accountId ?? null
  const months = query?.months ?? 0
  const from = query?.range?.from
  const to = query?.range?.to
  const active = query !== null

  useEffect(() => {
    if (!active) return
    const range = from && to ? { from, to } : null
    const key = queryKey({ accountId, months, range }, nonce)
    let alive = true
    const request = range
      ? getDashboard(accountId ?? undefined, undefined, undefined, range.from, range.to)
      : getDashboard(accountId ?? undefined, months, months)
    request
      .then((data) => alive && setState({ key, data }))
      .catch((error: unknown) => alive && setState((prev) => ({ key, error, data: prev?.data })))
    return () => {
      alive = false
    }
  }, [active, accountId, months, from, to, nonce])

  const reload = useCallback(() => setNonce((n) => n + 1), [])
  const currentKey = query ? queryKey(query, nonce) : null
  return {
    data: state?.data ?? null,
    error: state && state.key === currentKey ? (state.error ?? null) : null,
    loading: active && (state === null || (state.key !== currentKey && state.data === undefined)),
    refreshing: active && state !== null && state.key !== currentKey,
    reload,
  }
}
