import api from './client'

export interface TwoFactorStatus {
  enabled: boolean
}

export interface TwoFactorSetup {
  manualEntryKey: string
  qrCodeDataUri: string
}

export interface TwoFactorConfirmResult {
  recoveryCodes: string[]
}

export const getTwoFactorStatus = () =>
  api.get<TwoFactorStatus>('/profile/2fa/status').then((r) => r.data)

export const setupTwoFactor = () =>
  api.post<TwoFactorSetup>('/profile/2fa/setup').then((r) => r.data)

export const confirmTwoFactor = (code: string) =>
  api.post<TwoFactorConfirmResult>('/profile/2fa/confirm', { code }).then((r) => r.data)

export const disableTwoFactor = (password: string) =>
  api.post('/profile/2fa/disable', { password })

export const resetUserTwoFactor = (userId: number) =>
  api.put(`/users/${userId}/2fa/reset`)

export const verifyTwoFactorLogin = (twoFactorToken: string, code: string) =>
  api.post<{
    token: string; userId: number; username: string; displayName: string
    role: string; mustChangePassword: boolean; showCountdown: boolean; mustSetup2FA: boolean
  }>('/auth/login/verify-2fa', { twoFactorToken, code }).then((r) => r.data)
