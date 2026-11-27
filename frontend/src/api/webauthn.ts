import api from './client'
import axios from 'axios'
import { createCredential, getAssertion } from '../lib/webauthn'

export interface WebAuthnCredentialItem {
  id: number
  name: string
  isDiscoverable: boolean
  createdAt: string
  lastUsedAt: string | null
}

export const getWebAuthnCredentials = () =>
  api.get<WebAuthnCredentialItem[]>('/profile/webauthn').then(r => r.data)

export const deleteWebAuthnCredential = (id: number) =>
  api.delete(`/profile/webauthn/${id}`)

// Registrierung — discoverable=true legt einen Passkey an (auch für passwortlosen Login
// nutzbar), discoverable=false einen reinen Sicherheitsschlüssel (nur als zweiter Faktor).
export async function registerWebAuthnCredential(name: string, discoverable: boolean) {
  const { data } = await api.post<{ options: Record<string, unknown>; ceremonyKey: string }>(
    '/profile/webauthn/register/begin', { discoverable })
  const attestationResponse = await createCredential(data.options)
  await api.post('/profile/webauthn/register/complete', {
    ceremonyKey: data.ceremonyKey, attestationResponse, name, discoverable,
  })
}

// Login-2FA-Schritt (nach Passwort, twoFactorToken statt Bearer-Auth — der User ist ja noch
// nicht eingeloggt). Nutzt die rohe axios-Instanz wie /auth/refresh, nicht die `api`-Instanz mit
// Authorization-Header.
export async function loginWithWebAuthn(twoFactorToken: string) {
  const { data } = await axios.post<{ options: Record<string, unknown>; ceremonyKey: string }>(
    '/api/auth/login/webauthn/begin', { twoFactorToken }, { withCredentials: true })
  const assertionResponse = await getAssertion(data.options)
  const r = await axios.post('/api/auth/login/webauthn/complete', {
    twoFactorToken, ceremonyKey: data.ceremonyKey, assertionResponse,
  }, { withCredentials: true })
  return r.data
}

// Passwortloser Login — kein Benutzername/Passwort, der Server identifiziert den User über das
// discoverable Credential selbst.
export async function loginWithPasskey() {
  const { data } = await axios.post<{ options: Record<string, unknown>; ceremonyKey: string }>(
    '/api/auth/login/passkey/begin', {}, { withCredentials: true })
  const assertionResponse = await getAssertion(data.options)
  const r = await axios.post('/api/auth/login/passkey/complete', {
    ceremonyKey: data.ceremonyKey, assertionResponse,
  }, { withCredentials: true })
  return r.data
}
