import type { SecurityShape } from './securityShape'

// What the passkey section of the security tab shows.
//  - 'full': list, remove and add (the server edition, where passkeys work)
//  - 'removeOnly': list and remove, no add button (the Windows program: stored passkeys cannot be used there, but they block turning
//    the authenticator app off, so the user must be able to remove them)
//  - 'hidden': nothing
export type PasskeySectionView = 'hidden' | 'full' | 'removeOnly'

export interface PasskeySectionInput {
  passkeysAvailable: boolean
  /** The two-factor status answer is in (or failed). */
  twoFactorAnswered: boolean
  /** Number of stored passkeys, null while the list loads. */
  count: number | null
  /** Loading the list failed. */
  loadFailed: boolean
  /** Last known shape of this tab (what was seen on an earlier visit). */
  shape: Partial<SecurityShape>
}

export function passkeySectionView({ passkeysAvailable, twoFactorAnswered, count, loadFailed, shape }: PasskeySectionInput): PasskeySectionView {
  const listKnown = count !== null || loadFailed
  if (!passkeysAvailable) {
    // The section is the last block of the tab, so it simply appears once the list is known: nothing below it can move. An empty list
    // keeps it away; a failed load shows it so the error is not swallowed.
    if (!listKnown) return 'hidden'
    return loadFailed || (count ?? 0) > 0 ? 'removeOnly' : 'hidden'
  }
  const answersIn = twoFactorAnswered && listKnown
  return answersIn || (shape.twofa !== undefined && shape.passkeys !== undefined) ? 'full' : 'hidden'
}
