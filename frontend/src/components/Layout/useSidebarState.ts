import { useCallback, useEffect, useState } from 'react'

const KEY = 'fluxo_sidebar_collapsed'
const NARROW = '(max-width: 900px)'

function readCollapsed(): boolean {
  try { return localStorage.getItem(KEY) === 'true' } catch { return false }
}

// Collapsed (icon rail) is remembered per browser. On narrow screens the same tree is a drawer over the content;
// whether the drawer is open is page state of AppLayout.
export function useSidebarState() {
  const [collapsed, setCollapsedState] = useState<boolean>(readCollapsed)
  const [narrow, setNarrow] = useState<boolean>(() => window.matchMedia(NARROW).matches)

  useEffect(() => {
    const mq = window.matchMedia(NARROW)
    const on = () => setNarrow(mq.matches)
    mq.addEventListener('change', on)
    return () => mq.removeEventListener('change', on)
  }, [])

  const setCollapsed = useCallback((v: boolean) => {
    setCollapsedState(v)
    try { localStorage.setItem(KEY, String(v)) } catch { /* in-memory only */ }
  }, [])

  return { collapsed, setCollapsed, narrow }
}
