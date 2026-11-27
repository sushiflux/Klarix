import { useCallback, useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import * as bankApi from '../../api/bankConnections'
import { useInform } from '../../components/dialogs/useConfirm'

const POLL_MS = 2000
const wait = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms))

/**
 * Starts the bank sync of one or more connections straight from the dashboard and waits until it is done.
 * App or push confirmation (decoupled TAN) is confirmed automatically; a flow that needs a typed TAN is cancelled with a clear message,
 * because the full TAN form lives on the accounts page. Every failure is shown in the shared error dialog.
 */
export function useQuickSync(onDone: () => void) {
  const { t } = useTranslation('dashboard')
  const inform = useInform()
  const [syncing, setSyncing] = useState(false)
  const alive = useRef(true)

  useEffect(() => {
    alive.current = true
    return () => {
      alive.current = false
    }
  }, [])

  const syncOne = useCallback(
    async (connId: number) => {
      const { syncKey } = await bankApi.startSync(connId)
      while (alive.current) {
        await wait(POLL_MS)
        if (!alive.current) return
        const s = await bankApi.getSyncStatus(connId, syncKey)
        if (s.status === 'TanRequired') {
          if (s.tanMedium) {
            await bankApi.submitTan(connId, syncKey, '')
          } else {
            await bankApi.cancelSync(connId, syncKey).catch(() => undefined)
            throw new Error(t('sync.tanNeeded'))
          }
        } else if (s.status === 'Error') {
          throw new Error(s.error || t('sync.unknown'))
        } else if (s.status === 'Success') {
          return
        }
      }
    },
    [t],
  )

  const start = useCallback(
    async (connectionIds: number[]) => {
      if (connectionIds.length === 0) return
      setSyncing(true)
      const results = await Promise.allSettled(connectionIds.map(syncOne))
      if (!alive.current) return
      setSyncing(false)
      onDone()
      const failed = results.find((r): r is PromiseRejectedResult => r.status === 'rejected')
      if (failed) await inform({ title: t('sync.failed'), error: failed.reason, tone: 'error' })
    },
    [syncOne, onDone, inform, t],
  )

  return { syncing, start }
}
