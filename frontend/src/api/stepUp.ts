import api from './client'

// Step-up token cache (memory only; the server keeps it in memory as well, backend-api.md section 5).
let token: string | null = null
let expiresAt = 0

export function getStepUpToken(): string | null {
  if (token && Date.now() < expiresAt) return token
  token = null
  return null
}

export function clearStepUp() {
  token = null
  expiresAt = 0
}

/** Re-authenticates (password, plus TOTP or recovery code when TOTP is on) and caches the token. */
export async function requestStepUp(password: string, code?: string): Promise<void> {
  const r = await api.post<{ stepUpToken: string; expiresInSeconds: number }>('/auth/step-up', { password, code: code || undefined })
  token = r.data.stepUpToken
  // 10 s safety margin so a request does not leave with a token that expires on the way
  expiresAt = Date.now() + Math.max(0, r.data.expiresInSeconds - 10) * 1000
}

export const getTwoFactorEnabled = () =>
  api.get<{ enabled: boolean }>('/profile/2fa/status').then((r) => r.data.enabled)
