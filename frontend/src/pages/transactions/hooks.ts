import { useCallback, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router'
import { useUrlPatch } from '../../hooks/useUrlParams'
import * as txApi from '../../api/transactions'
import * as recurApi from '../../api/recurringTransactions'
import * as catApi from '../../api/categories'
import * as accApi from '../../api/accounts'
import * as bankApi from '../../api/bankConnections'
import * as lendersApi from '../../api/lenders'
import type { Acc, Cat, RT, Suggestion, Tx } from './shared'
import { STORAGE_KEYS } from '../../storage/keys'

// ─── URL state ──────────────────────────────────────────────────────────────

/**
 * Query parameters of the page. `update` applies several keys in ONE navigation (replace semantics) on the live address, so a reset of
 * five filters never loses an update. An empty value removes the key.
 */
export function useUrlParams() {
  const [params] = useSearchParams()
  const update = useUrlPatch()
  return { params, update }
}

// ─── Bulk selection (kept per browser tab, survives F5) ─────────────────────

const SELECTION_KEY = STORAGE_KEYS.txSelection

function readSelection(): number[] {
  try {
    const raw = sessionStorage.getItem(SELECTION_KEY)
    const parsed: unknown = raw ? JSON.parse(raw) : []
    return Array.isArray(parsed) ? parsed.filter((n): n is number => Number.isInteger(n)) : []
  } catch {
    return []
  }
}

/**
 * The selected transaction ids. They can be thousands (select all), so they live in sessionStorage instead of the URL; the
 * selection still survives a reload. Ids that no longer exist are ignored by the caller.
 */
export function useSelection(): [Set<number>, (next: Set<number> | ((prev: Set<number>) => Set<number>)) => void] {
  const [ids, setIds] = useState<Set<number>>(() => new Set(readSelection()))
  // The latest value lives in a ref as well, so two changes in a row (a fast double click) never start from a stale copy.
  const latest = useRef(ids)
  const set = useCallback((next: Set<number> | ((prev: Set<number>) => Set<number>)) => {
    const value = typeof next === 'function' ? next(latest.current) : next
    latest.current = value
    setIds(value)
    try {
      if (value.size === 0) sessionStorage.removeItem(SELECTION_KEY)
      else sessionStorage.setItem(SELECTION_KEY, JSON.stringify([...value]))
    } catch {
      /* storage refused: the selection stays in memory only */
    }
  }, [])
  return [ids, set]
}

// ─── Data ───────────────────────────────────────────────────────────────────

export interface PageData {
  transactions: Tx[]
  recurring: RT[]
  categories: Cat[]
  accounts: Acc[]
  bankConnections: bankApi.BankConnection[]
  suggestions: Suggestion[]
  lenders: lendersApi.Lender[]
}

const EMPTY: PageData = { transactions: [], recurring: [], categories: [], accounts: [], bankConnections: [], suggestions: [], lenders: [] }

const list = <T,>(value: unknown): T[] => (Array.isArray(value) ? (value as T[]) : [])

async function fetchMain(): Promise<Omit<PageData, 'suggestions' | 'lenders'>> {
  const [txs, rts, cats, accs, banks] = await Promise.all([
    txApi.getAll(),
    recurApi.getAll(),
    catApi.getAll(),
    accApi.getAll(),
    bankApi.getAll(),
  ])
  return { transactions: list<Tx>(txs), recurring: list<RT>(rts), categories: list<Cat>(cats), accounts: list<Acc>(accs), bankConnections: list<bankApi.BankConnection>(banks) }
}

// Suggestions scan 12 months and are slower, lenders only matter for the loan dialog: both load separately and a failure only
// hides that part (best-effort background work, never blocks the page).
async function fetchExtras(): Promise<Pick<PageData, 'suggestions' | 'lenders'>> {
  const [suggestions, lenders] = await Promise.all([
    recurApi.getSuggestions().then((s) => list<Suggestion>(s), () => [] as Suggestion[]),
    lendersApi.getAll().then((l) => list<lendersApi.Lender>(l), () => [] as lendersApi.Lender[]),
  ])
  return { suggestions, lenders }
}

/** Loads everything the page shows. `reload()` is for refreshes after an action; a failure lands in `loadError`, it never throws. */
export function usePageData() {
  const [data, setData] = useState<PageData>(EMPTY)
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<unknown>(null)
  const alive = useRef(true)

  useEffect(() => {
    alive.current = true
    void fetchMain()
      .then((main) => {
        if (!alive.current) return
        setData((prev) => ({ ...prev, ...main }))
        setLoadError(null)
      })
      .catch((e: unknown) => {
        if (alive.current) setLoadError(e)
      })
      .finally(() => {
        if (alive.current) setLoading(false)
      })
    void fetchExtras().then((extras) => {
      if (alive.current) setData((prev) => ({ ...prev, ...extras }))
    })
    return () => {
      alive.current = false
    }
  }, [])

  const reload = useCallback(async () => {
    try {
      const [main, extras] = await Promise.all([fetchMain(), fetchExtras()])
      if (!alive.current) return
      setData({ ...main, ...extras })
      setLoadError(null)
    } catch (e) {
      if (alive.current) setLoadError(e)
    }
  }, [])

  const patch = useCallback((fn: (prev: PageData) => PageData) => setData(fn), [])

  return { data, loading, loadError, reload, patch }
}
