import { useCallback, useEffect, useRef, useState } from 'react'
import i18n from '../../i18n'
import * as bankApi from '../../api/bankConnections'
import { extractApiError, type ApiError } from '../../api/errors'
import { syncFailure } from './syncError'

export type SyncPhase = 'idle' | 'starting' | 'running' | 'tan' | 'error'

export interface SyncState {
  phase: SyncPhase
  connId: number | null
  /** Set while the bank wants an app confirmation (decoupled); the app confirms it itself. Empty: a TAN or a manual confirmation is expected. */
  tanMedium?: string
  error: ApiError | null
}

export type SyncOutcome = { ok: true; imported?: number } | { ok: false; cancelled?: boolean; error?: ApiError }

const IDLE: SyncState = { phase: 'idle', connId: null, error: null }
const POLL_MS = 2000
const TIMEOUT_MS = 120_000

interface Live {
  run: number
  connId?: number
  key?: string
  poll?: ReturnType<typeof setInterval>
  timeout?: ReturnType<typeof setTimeout>
  finish?: (outcome: SyncOutcome) => void
}

/**
 * One bank synchronisation at a time: starts it, polls the status, hands over the TAN and reports the result.
 * The one place for the flow, used by the quick sync on the account cards and by the account setup.
 * Failures are kept as API errors (code, message, error id) so they can be shown complete and copyable.
 */
export function useBankSync() {
  const [state, setState] = useState<SyncState>(IDLE)
  const live = useRef<Live>({ run: 0 })

  const stopTimers = useCallback(() => {
    const l = live.current
    if (l.poll) clearInterval(l.poll)
    if (l.timeout) clearTimeout(l.timeout)
    l.poll = undefined
    l.timeout = undefined
  }, [])

  const abandon = useCallback(() => {
    live.current.run++
    stopTimers()
  }, [stopTimers])

  // Leaving the screen ends the polling (the server-side sync is simply no longer watched)
  useEffect(() => abandon, [abandon])

  /** Ends the run `run` with the given result, unless a newer run or a cancel has replaced it. */
  const settle = useCallback((run: number, outcome: SyncOutcome, next: SyncState) => {
    const l = live.current
    if (l.run !== run) return
    stopTimers()
    const finish = l.finish
    l.finish = undefined
    setState(next)
    finish?.(outcome)
  }, [stopTimers])

  /** Starts the sync of one bank connection; resolves when it ended (success, failure or cancel). */
  const start = useCallback((connId: number) => new Promise<SyncOutcome>((resolve) => {
    const l = live.current
    stopTimers()
    l.finish?.({ ok: false, cancelled: true })
    const run = ++l.run
    l.finish = resolve
    l.connId = connId
    l.key = undefined
    setState({ phase: 'starting', connId, error: null })

    const fail = (error: ApiError) => settle(run, { ok: false, error }, { phase: 'error', connId, error })

    bankApi.startSync(connId).then(({ syncKey }) => {
      if (live.current.run !== run) return
      live.current.key = syncKey
      setState({ phase: 'running', connId, error: null })
      const statusPath = `/api/bank-connections/${connId}/sync/${syncKey}`
      let busy = false
      let autoSent = false

      live.current.timeout = setTimeout(() => {
        bankApi.cancelSync(connId, syncKey).catch(() => undefined)
        fail({ code: 'client.sync_timeout', message: i18n.t('sync.timeout', { ns: 'bank' }) as string })
      }, TIMEOUT_MS)

      live.current.poll = setInterval(async () => {
        if (busy) return
        busy = true
        try {
          const s = await bankApi.getSyncStatus(connId, syncKey)
          if (live.current.run !== run) return
          if (s.status === 'TanRequired') {
            setState({ phase: 'tan', connId, tanMedium: s.tanMedium || undefined, error: null })
            // App/push confirmation (decoupled): there is no TAN to type, so it is confirmed once, automatically
            if (s.tanMedium && !autoSent) {
              autoSent = true
              await bankApi.submitTan(connId, syncKey, '')
            }
          } else if (s.status === 'Running') {
            autoSent = false
            setState((prev) => (prev.phase === 'tan' ? { phase: 'running', connId, error: null } : prev))
          } else if (s.status === 'Success') {
            settle(run, { ok: true, imported: s.imported }, IDLE)
          } else {
            fail(syncFailure(s.error, statusPath, s.errorCode))
          }
        } catch (err) {
          if (live.current.run === run) fail(extractApiError(err))
        } finally {
          busy = false
        }
      }, POLL_MS)
    }).catch((err: unknown) => {
      if (live.current.run === run) fail(extractApiError(err))
    })
  }), [settle, stopTimers])

  /** Hands the TAN (empty for "confirmed in the banking app") to the running sync. */
  const submitTan = useCallback(async (tan: string) => {
    const { connId, key, run } = live.current
    if (connId === undefined || !key) return
    try {
      await bankApi.submitTan(connId, key, tan)
      setState((prev) => (prev.phase === 'tan' ? { phase: 'running', connId, error: null } : prev))
    } catch (err) {
      const error = extractApiError(err)
      settle(run, { ok: false, error }, { phase: 'error', connId, error })
    }
  }, [settle])

  /** Stops watching the sync (and tells the server to drop it); also closes an error state. */
  const cancel = useCallback(() => {
    const l = live.current
    const { connId, key, finish } = l
    abandon()
    l.finish = undefined
    l.key = undefined
    setState(IDLE)
    if (connId !== undefined && key) bankApi.cancelSync(connId, key).catch(() => undefined)
    finish?.({ ok: false, cancelled: true })
  }, [abandon])

  return { state, start, submitTan, cancel }
}
