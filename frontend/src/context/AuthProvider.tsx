import { useCallback, useState, type ReactNode } from 'react'
import { login as apiLogin, logout as apiLogout, setup as apiSetup, type LoginResult } from '../api/auth'
import { clearStepUp } from '../api/stepUp'
import { verifyTwoFactorLogin } from '../api/twoFactor'
import { loginWithWebAuthn as apiLoginWithWebAuthn, loginWithPasskey as apiLoginWithPasskey } from '../api/webauthn'
import { AuthContext, buildUser, persistUser, readStoredUser, type LoginData, type User } from './authState'
import { STORAGE_KEYS } from '../storage/keys'

export function AuthProvider({ children }: { children: ReactNode }) {
  // Read before the first render: the first paint already knows the user, so a reload never flashes the sign-in page
  const [user, setUser] = useState<User | null>(readStoredUser)

  const finishLogin = (data: { token: string } & LoginData): User => {
    try { localStorage.setItem(STORAGE_KEYS.token, data.token) } catch { /* storage refused */ }
    const u = buildUser(data)
    persistUser(u)
    setUser(u)
    return u
  }

  const login = async (username: string, password: string) => {
    const data: LoginResult = await apiLogin(username, password)
    if ('twoFactorRequired' in data) return data
    return finishLogin(data)
  }

  const setup = async (username: string, password: string, displayName: string, setupCode: string): Promise<User> => {
    const data = await apiSetup(username, password, displayName, setupCode)
    return finishLogin(data)
  }

  const completeTwoFactorLogin = async (twoFactorToken: string, code: string): Promise<User> => {
    const data = await verifyTwoFactorLogin(twoFactorToken, code)
    return finishLogin(data)
  }

  const completeWebAuthnLogin = async (twoFactorToken: string): Promise<User> => {
    const data = await apiLoginWithWebAuthn(twoFactorToken)
    return finishLogin(data)
  }

  const loginWithPasskey = async (): Promise<User> => {
    const data = await apiLoginWithPasskey()
    return finishLogin(data)
  }

  const clearMustChangePassword = () => {
    if (!user) return
    const updated = { ...user, mustChangePassword: false }
    persistUser(updated)
    setUser(updated)
  }

  const clearMustSetup2FA = () => {
    if (!user) return
    const updated = { ...user, mustSetup2FA: false }
    persistUser(updated)
    setUser(updated)
  }

  const setDisplayName = (displayName: string) => {
    if (!user) return
    const updated = { ...user, displayName }
    persistUser(updated)
    setUser(updated)
  }

  const logout = useCallback(async () => {
    // Always asks the server first (it ends the session and the refresh cookie even when the access token has expired);
    // /auth/* is never refreshed by the client, so an expired token cannot delay or block the sign-out.
    try { await apiLogout() } catch { /* the local state is cleared regardless */ }
    clearStepUp()
    try {
      localStorage.removeItem(STORAGE_KEYS.token)
      localStorage.removeItem(STORAGE_KEYS.user)
    } catch { /* storage refused */ }
    setUser(null)
  }, [])

  return (
    <AuthContext.Provider
      value={{ user, loading: false, login, setup, completeTwoFactorLogin, completeWebAuthnLogin, loginWithPasskey, logout, clearMustChangePassword, clearMustSetup2FA, setDisplayName }}
    >
      {children}
    </AuthContext.Provider>
  )
}
