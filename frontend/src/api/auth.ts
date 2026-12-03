import api from './client'

export interface LoginResponse {
  token: string
  userId: number
  username: string
  displayName: string
  role: string
  mustChangePassword: boolean
  mustSetup2FA: boolean
  showCountdown: boolean
}

export interface TwoFactorRequiredResponse {
  twoFactorRequired: true
  twoFactorToken: string
  methods: ('totp' | 'webauthn')[]
}

export type LoginResult = LoginResponse | TwoFactorRequiredResponse

export interface SetupState {
  required: boolean
  /** False in the Windows program: the first account is created without a setup code. Absent (older server) = required. */
  codeRequired?: boolean
  // Name of the file that holds the setup code (only while setup is required)
  codeFile?: string
}

export const login = (username: string, password: string) =>
  api.post<LoginResult>('/auth/login', { username, password }).then((r) => r.data)

export const logout = () => api.post('/auth/logout').catch(() => {})

export const getSetupState = () =>
  api.get<SetupState>('/auth/setup-required').then((r) => r.data)

export const isSetupRequired = () => getSetupState().then((s) => s.required)

// setupCode is required by the server edition; the Windows program sends none (the field is left out of the request when empty)
export const setup = (username: string, password: string, displayName: string, setupCode?: string) =>
  api.post<LoginResponse>('/auth/setup', { username, password, displayName, setupCode: setupCode || undefined }).then((r) => r.data)
