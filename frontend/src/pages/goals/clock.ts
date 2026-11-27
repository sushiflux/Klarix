import { useSyncExternalStore } from 'react'

// Time as an external store, so components never call Date.now() while rendering (react-hooks/purity) and stay correct across midnight.

const pad = (n: number) => String(n).padStart(2, '0')

/** Local calendar day as `YYYY-MM-DD`. */
export const isoDay = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`

/** Whole calendar days from `from` to `to` (both `YYYY-MM-DD`, any trailing time part is ignored). Negative when `to` is earlier. */
export function dayDiff(from: string, to: string): number {
  const [fy, fm, fd] = from.slice(0, 10).split('-').map(Number)
  const [ty, tm, td] = to.slice(0, 10).split('-').map(Number)
  return Math.round((Date.UTC(ty, tm - 1, td) - Date.UTC(fy, fm - 1, fd)) / 86_400_000)
}

function subscribeMinute(onChange: () => void) {
  const id = setInterval(onChange, 60_000)
  return () => clearInterval(id)
}

/** Today as `YYYY-MM-DD` in the local time zone; changes at midnight without a reload. */
export function useToday(): string {
  return useSyncExternalStore(subscribeMinute, () => isoDay(new Date()))
}

// A shared 100 ms clock for live counters. The snapshot is cached; while nobody listens it is refreshed on read when older than 50 ms.
let cached = Date.now()
let timer: ReturnType<typeof setInterval> | undefined
const listeners = new Set<() => void>()

function subscribeNow(onChange: () => void) {
  listeners.add(onChange)
  if (timer === undefined) {
    cached = Date.now()
    timer = setInterval(() => {
      cached = Date.now()
      listeners.forEach((l) => l())
    }, 100)
  }
  return () => {
    listeners.delete(onChange)
    if (listeners.size === 0 && timer !== undefined) {
      clearInterval(timer)
      timer = undefined
    }
  }
}

function snapshotNow() {
  if (timer === undefined) {
    const n = Date.now()
    if (n - cached > 50) cached = n
  }
  return cached
}

/** Milliseconds since the epoch, ticking every 100 ms while the component is mounted. */
export function useNow(): number {
  return useSyncExternalStore(subscribeNow, snapshotNow)
}
