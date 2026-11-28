import api from './client'
import { STORAGE_KEYS } from '../storage/keys'

export interface ProfileDto {
  username: string
  displayName: string
  email: string
  playDashboardAnimations: boolean
  iconPack: string
}

export interface UpdateProfileRequest {
  displayName: string
  email: string
  playDashboardAnimations: boolean
  iconPack: string
}

export interface ChangePasswordRequest {
  currentPassword: string
  newPassword: string
}

// The own password change ends all other sessions; the answer carries the new access token of THIS device.
export interface ChangePasswordResult {
  token: string
  mustSetup2FA: boolean
}

export const getProfile = () =>
  api.get<ProfileDto>('/profile').then((r) => r.data)

export const updateProfile = (req: UpdateProfileRequest) =>
  api.put<ProfileDto>('/profile', req).then((r) => r.data)

// Stores the new access token right away: the old one is revoked by the server immediately.
export const changePassword = async (req: ChangePasswordRequest): Promise<ChangePasswordResult> => {
  const res = await api.put<ChangePasswordResult>('/profile/password', req)
  if (res.data?.token) localStorage.setItem(STORAGE_KEYS.token, res.data.token)
  return res.data
}
