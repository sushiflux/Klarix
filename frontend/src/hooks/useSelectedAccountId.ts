import { useSearchParams } from 'react-router'
import { useAccountsPresence } from '../context/AccountsContext'
import { useAuth } from '../context/AuthContext'
import { readRemembered, resolveSelection } from './accountSelection'

/**
 * The account choice as it is right now (`?account=` of the address, else the last choice of this user, else the account created
 * first), read only: unlike `useAccountSelection` it never writes the address or the memory, so the frame (sidebar) can follow the
 * choice on every page without adding `?account=` to pages that have no account selection of their own.
 * `selectedId` null means "Alle Konten" (and also: no account yet; check `ready` and the accounts first).
 */
export function useSelectedAccountId(): { ready: boolean; selectedId: number | null } {
  const { accounts, loading } = useAccountsPresence()
  const { user } = useAuth()
  const [params] = useSearchParams()
  const userId = user?.userId ?? null
  if (loading || userId === null) return { ready: false, selectedId: null }
  const ids = accounts.map((s) => s.account.id)
  return { ready: true, selectedId: resolveSelection(ids, params.get('account'), () => readRemembered(userId)).id }
}
