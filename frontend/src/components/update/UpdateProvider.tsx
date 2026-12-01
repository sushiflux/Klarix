import type { ReactNode } from 'react'
import { useAuth } from '../../context/AuthContext'
import { UpdateContext } from './updateContext'
import { useUpdateState } from './useUpdateState'

/**
 * Mount once inside the signed-in layout. Only administrators load the update state (and poll while an update runs); everybody else
 * gets the plain icon and no request is made. The info icon, the update slot and the update window read the same state.
 */
export default function UpdateProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const controller = useUpdateState(!!user?.isAdmin)
  return <UpdateContext.Provider value={controller}>{children}</UpdateContext.Provider>
}
