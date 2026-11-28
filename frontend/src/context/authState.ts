import { createContext, useContext } from 'react'
import { STORAGE_KEYS } from '../storage/keys'

// State, types and hook of the sign-in context. The provider component lives in AuthProvider.tsx so that file only exports a
// component (fast refresh); AuthContext.ts re-exports both, the import path of every page stays '../context/AuthContext'.

export interface User {
  userId: number
  username: string
  displayName: string
  role: string
  isAdmin: boolean
  mustChangePassword: boolean
  mustSetup2FA: boolean
  showCountdown: boolean
}

export interface LoginData {
  userId: number; username: string; displayName: string; role: string
  mustChangePassword?: boolean; mustSetup2FA?: boolean; showCountdown?: boolean
}

export type TwoFactorChallenge = { twoFactorRequired: true; twoFactorToken: string; methods: ('totp' | 'webauthn')[] }

export interface AuthCtx {
  user: User | null
  /** Kept for old call sites: the stored user is read synchronously, so this is always false. */
  loading: boolean
  login: (username: string, password: string) => Promise<User | TwoFactorChallenge>
  /** First-run setup: needs the setup code the server wrote into its data folder (backend-api.md, section 3). */
  setup: (username: string, password: string, displayName: string, setupCode: string) => Promise<User>
  completeTwoFactorLogin: (twoFactorToken: string, code: string) => Promise<User>
  completeWebAuthnLogin: (twoFactorToken: string) => Promise<User>
  loginWithPasskey: () => Promise<User>
  logout: () => void
  clearMustChangePassword: () => void
  clearMustSetup2FA: () => void
  /** The profile was saved: the top bar shows the new display name at once (and after a reload). */
  setDisplayName: (displayName: string) => void
}

export const AuthContext = createContext<AuthCtx>(null!)
export const useAuth = () => useContext(AuthContext)

export function buildUser(data: LoginData): User {
  return {
    ...data,
    isAdmin: data.role === 'Administrator',
    mustChangePassword: data.mustChangePassword ?? false,
    mustSetup2FA: data.mustSetup2FA ?? false,
    showCountdown: data.showCountdown ?? false,
  }
}

export function persistUser(u: User) {
  try {
    localStorage.setItem(STORAGE_KEYS.user, JSON.stringify({
      userId: u.userId, username: u.username, displayName: u.displayName, role: u.role,
      mustChangePassword: u.mustChangePassword, mustSetup2FA: u.mustSetup2FA, showCountdown: u.showCountdown,
    }))
  } catch { /* storage refused: the user stays signed in for this page load only */ }
}

/** The user of the last sign-in, read once before the first render (F5 keeps the session and the view). */
export function readStoredUser(): User | null {
  try {
    const token = localStorage.getItem(STORAGE_KEYS.token)
    const stored = localStorage.getItem(STORAGE_KEYS.user)
    if (!token || !stored) return null
    const parsed = JSON.parse(stored) as LoginData & { isAdmin?: boolean }
    if (!parsed.role) parsed.role = parsed.isAdmin ? 'Administrator' : 'Benutzer'
    return buildUser(parsed)
  } catch {
    return null
  }
}
