import { STORAGE_KEYS } from '../../storage/keys'

// The last known shape of the security tab per user: whether two-factor is on and whether there is at least one passkey. Only these two
// booleans, nothing secret. They let the tab lay out invisible stand-ins of the right size while the answers load, so nothing moves.
export interface SecurityShape {
  twofa: boolean
  passkeys: boolean
}

type Store = Record<string, Partial<SecurityShape>>

function readStore(): Store {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(STORAGE_KEYS.securityShape) ?? '{}')
    return parsed && typeof parsed === 'object' ? (parsed as Store) : {}
  } catch {
    return {}
  }
}

/** What is remembered for this user; a field is undefined while that answer has never been seen. */
export function readSecurityShape(userId: number | undefined): Partial<SecurityShape> {
  if (userId == null) return {}
  const entry = readStore()[String(userId)]
  return {
    twofa: typeof entry?.twofa === 'boolean' ? entry.twofa : undefined,
    passkeys: typeof entry?.passkeys === 'boolean' ? entry.passkeys : undefined,
  }
}

export function writeSecurityShape(userId: number | undefined, part: Partial<SecurityShape>) {
  if (userId == null) return
  try {
    const store = readStore()
    store[String(userId)] = { ...store[String(userId)], ...part }
    localStorage.setItem(STORAGE_KEYS.securityShape, JSON.stringify(store))
  } catch {
    /* storage refused: the tab simply has no stand-in next time */
  }
}
