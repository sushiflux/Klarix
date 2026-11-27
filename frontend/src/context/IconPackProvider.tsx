import { useEffect, useState, type ReactNode } from 'react'
import { useAuth } from './AuthContext'
import { getProfile } from '../api/profile'
import type { IconPackId } from '../data/iconPacks'
import { DEFAULT_ICON_PACK, ICON_PACK_STORAGE_KEY, IconPackContext, isValidIconPack, readStoredIconPack } from './iconPackState'

export function IconPackProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const userId = user?.userId ?? null
  // The localStorage mirror makes a reload render the last known pack at once without waiting for the profile request;
  // the server value replaces it as soon as it arrives (it may have been changed on another device).
  const [chosen, setChosen] = useState<IconPackId>(readStoredIconPack)
  // The server value of the signed-in user; without a user the default applies (derived, no reset inside an effect)
  const [server, setServer] = useState<{ userId: number; pack: IconPackId } | null>(null)

  useEffect(() => {
    if (userId === null) return
    let cancelled = false
    getProfile().then((p) => {
      if (cancelled) return
      const pack = isValidIconPack(p.iconPack) ? p.iconPack : DEFAULT_ICON_PACK
      setServer({ userId, pack })
      try { localStorage.setItem(ICON_PACK_STORAGE_KEY, pack) } catch { /* storage may be blocked */ }
    }).catch(() => {})
    return () => { cancelled = true }
  }, [userId])

  const iconPack: IconPackId = userId === null ? DEFAULT_ICON_PACK : server && server.userId === userId ? server.pack : chosen

  const setIconPack = (pack: IconPackId) => {
    setChosen(pack)
    if (userId !== null) setServer({ userId, pack })
    try { localStorage.setItem(ICON_PACK_STORAGE_KEY, pack) } catch { /* storage may be blocked */ }
  }

  return <IconPackContext.Provider value={{ iconPack, setIconPack }}>{children}</IconPackContext.Provider>
}
