import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import StatusPage from './StatusPage'
import { MAINTENANCE_EVENT, NETWORK_ERROR_EVENT } from '../../api/client'
import { isUpdateRestarting } from '../../api/updates'

async function probe(path: string): Promise<Response | null> {
  try {
    const ctrl = new AbortController()
    const timer = setTimeout(() => ctrl.abort(), 6000)
    const res = await fetch(path, { cache: 'no-store', signal: ctrl.signal })
    clearTimeout(timer)
    return res
  } catch {
    return null
  }
}

/**
 * Full-page layer for two global conditions of the API client: maintenance mode (503 "maintenance", with the server's message)
 * and "server not reachable" (a network error that a probe of /api/health confirms). It is laid over the app, not inserted into it.
 * Both pages check again by themselves and have a "Try again" button.
 */
export default function ApiStatusGate({ children }: { children: ReactNode }) {
  const [maintenance, setMaintenance] = useState<string | null>(null)
  const [offline, setOffline] = useState(false)
  const probing = useRef(false)

  const checkReachable = useCallback(async () => {
    if (probing.current) return
    probing.current = true
    const res = await probe('/api/health')
    probing.current = false
    // /api/health is exempt from maintenance mode and every other gate, so anything but 200 means the server is not really there
    // (no answer, or a gateway/proxy error page)
    setOffline(!(res && res.ok))
  }, [])

  const checkMaintenance = useCallback(async () => {
    const res = await probe('/api/app-settings/public')
    if (!res) return
    try {
      const body = (await res.json()) as { maintenanceEnabled?: boolean }
      if (!body.maintenanceEnabled) {
        setMaintenance(null)
        window.location.reload()
      }
    } catch {
      /* keep showing the page */
    }
  }, [])

  useEffect(() => {
    const onMaintenance = (e: Event) => {
      const msg = (e as CustomEvent<{ message?: string }>).detail?.message
      setMaintenance(msg ?? '')
    }
    // While an update restarts the app, every request fails on purpose: the update display owns that state (reconnect, counter, reload),
    // so the full-page "server not reachable" layer stays out of the way.
    const onNetwork = () => { if (!isUpdateRestarting()) void checkReachable() }
    window.addEventListener(MAINTENANCE_EVENT, onMaintenance)
    window.addEventListener(NETWORK_ERROR_EVENT, onNetwork)
    window.addEventListener('offline', onNetwork)
    return () => {
      window.removeEventListener(MAINTENANCE_EVENT, onMaintenance)
      window.removeEventListener(NETWORK_ERROR_EVENT, onNetwork)
      window.removeEventListener('offline', onNetwork)
    }
  }, [checkReachable])

  // While a page is up it re-checks on its own.
  useEffect(() => {
    if (!offline) return
    const timer = setInterval(() => void checkReachable(), 5000)
    return () => clearInterval(timer)
  }, [offline, checkReachable])

  useEffect(() => {
    if (maintenance === null) return
    const timer = setInterval(() => void checkMaintenance(), 30000)
    return () => clearInterval(timer)
  }, [maintenance, checkMaintenance])

  return (
    <>
      {children}
      {(offline || maintenance !== null) && (
        <div className="cl-status-overlay">
          {offline ? (
            <StatusPage code="offline" onRetry={() => void checkReachable()} />
          ) : (
            <StatusPage code={503} message={maintenance || undefined} onRetry={() => void checkMaintenance()} primary={{ label: 'Reload page', onClick: () => window.location.reload() }} />
          )}
        </div>
      )}
    </>
  )
}
