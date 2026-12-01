import { useState } from 'react'
import { useDevMode } from '../../context/DevModeContext'
import { MOCK_ACCOUNTS } from '../../dev/mockData'
import { useAccountSelection, type AccountSelection } from '../../hooks/useAccountSelection'

/**
 * The account choice of the savings goals and loans pages: the shared selection (`?account=`, remembered per user, "Alle Konten" last),
 * or in dev mock mode a local choice among the mock accounts, so the filter can be tried without a server.
 */
export function useAccountScope(): AccountSelection {
  const real = useAccountSelection()
  const { isMockActive } = useDevMode()
  const [mockId, setMockId] = useState<number | null>(MOCK_ACCOUNTS[0].account.id)
  if (!isMockActive) return real
  return {
    accounts: MOCK_ACCOUNTS,
    ready: true,
    selectedId: mockId,
    selected: MOCK_ACCOUNTS.find((s) => s.account.id === mockId),
    canChoose: true,
    select: setMockId,
  }
}
