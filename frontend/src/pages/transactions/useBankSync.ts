import { useCallback, useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import * as bankApi from '../../api/bankConnections'
import type { ApiError } from '../../api/errors'
import { syncFailure } from '../accounts/syncError'

export interface SyncFailure {
  bank: string
  error: unknown
}

const POLL_MS = 2000
const TIMEOUT_MS = 120_000

// A failure the client itself detects, shaped like an API error so the notice shows its code and offers the complete copy
const clientFailure = (code: string, message: string): ApiError => ({ code, message })

const sleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms))

/**
 * Starts the async FinTS sync of every connection in parallel and polls each one until it ends (same flow as the Accounts page:
 * start, poll every 2 s, push-TAN is confirmed automatically). A bank that wants a manually entered TAN is stopped with a clear
 * message instead of waiting forever; every run has the 2-minute timeout from the project notes.
 */
export function useBankSync(onFinished: () => Promise<void>) {
  const { t } = useTranslation('transactions')
  const [running, setRunning] = useState(false)
  const stopped = useRef(false)
  const finishedRef = useRef(onFinished)
  useEffect(() => {
    finishedRef.current = onFinished
  })
  useEffect(() => {
    stopped.current = false
    return () => {
      stopped.current = true
    }
  }, [])

  const syncOne = useCallback(
    async (connId: number) => {
      const { syncKey } = await bankApi.startSync(connId)
      const deadline = Date.now() + TIMEOUT_MS
      while (!stopped.current) {
        await sleep(POLL_MS)
        if (stopped.current) return
        const s = await bankApi.getSyncStatus(connId, syncKey)
        if (s.status === 'Success') return
        if (s.status === 'Error') throw syncFailure(s.error || t('sync.unknown'), `/api/bank-connections/${connId}/sync/${syncKey}`, s.errorCode)
        if (s.status === 'TanRequired') {
          if (s.tanMedium) {
            // App/push confirmation: nothing to type, confirm so the bank can continue.
            await bankApi.submitTan(connId, syncKey, '')
          } else {
            await bankApi.cancelSync(connId, syncKey).catch(() => undefined)
            throw clientFailure('client.sync_tan_needed', t('sync.tanNeeded'))
          }
        }
        if (Date.now() > deadline) {
          await bankApi.cancelSync(connId, syncKey).catch(() => undefined)
          throw clientFailure('client.sync_timeout', t('sync.timeout'))
        }
      }
    },
    [t],
  )

  /** Resolves with one entry per failed connection (empty when everything worked). */
  const syncAll = useCallback(
    async (connections: bankApi.BankConnection[]): Promise<SyncFailure[]> => {
      setRunning(true)
      try {
        const results = await Promise.allSettled(connections.map((bc) => syncOne(bc.id)))
        const failures: SyncFailure[] = []
        results.forEach((r, i) => {
          if (r.status === 'rejected') failures.push({ bank: connections[i].bankName, error: r.reason })
        })
        if (!stopped.current) await finishedRef.current()
        return failures
      } finally {
        if (!stopped.current) setRunning(false)
      }
    },
    [syncOne],
  )

  return { running, syncAll }
}
