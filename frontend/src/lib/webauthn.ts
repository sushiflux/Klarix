// Dünne Wrapper um navigator.credentials.create()/.get() — die Backend-Optionen kommen als JSON
// mit base64url-codierten Byte-Feldern (challenge, user.id, excludeCredentials[].id,
// allowCredentials[].id — Fido2NetLib serialisiert das standardmäßig so), die Browser-API braucht
// dafür aber echte ArrayBuffer. PublicKeyCredential.prototype.toJSON() übernimmt umgekehrt die
// Rückrichtung (Antwort → base64url-JSON), das Format passt exakt zu dem, was Fido2NetLib beim
// Deserialisieren von AuthenticatorAttestation-/AssertionRawResponse erwartet.

function base64UrlToBuffer(base64url: string): ArrayBuffer {
  const padding = '='.repeat((4 - (base64url.length % 4)) % 4)
  const base64 = (base64url + padding).replace(/-/g, '+').replace(/_/g, '/')
  const raw = atob(base64)
  const bytes = new Uint8Array(raw.length)
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i)
  return bytes.buffer
}

interface RawCredentialDescriptor { id: string; type: string; transports?: string[] }

export async function createCredential(options: Record<string, unknown>) {
  const excludeCredentials = (options.excludeCredentials as RawCredentialDescriptor[] | undefined ?? [])
    .map(c => ({ ...c, id: base64UrlToBuffer(c.id) }))
  const user = options.user as { id: string; name: string; displayName: string }

  const publicKey = {
    ...options,
    challenge: base64UrlToBuffer(options.challenge as string),
    user: { ...user, id: base64UrlToBuffer(user.id) },
    excludeCredentials,
  } as PublicKeyCredentialCreationOptions

  const credential = await navigator.credentials.create({ publicKey }) as PublicKeyCredential & { toJSON(): unknown }
  if (!credential) throw new Error('Registrierung abgebrochen.')
  return credential.toJSON()
}

export async function getAssertion(options: Record<string, unknown>) {
  const allowCredentials = (options.allowCredentials as RawCredentialDescriptor[] | undefined ?? [])
    .map(c => ({ ...c, id: base64UrlToBuffer(c.id) }))

  const publicKey = {
    ...options,
    challenge: base64UrlToBuffer(options.challenge as string),
    allowCredentials,
  } as PublicKeyCredentialRequestOptions

  const credential = await navigator.credentials.get({ publicKey }) as PublicKeyCredential & { toJSON(): unknown }
  if (!credential) throw new Error('Anmeldung abgebrochen.')
  return credential.toJSON()
}

export const isWebAuthnSupported = () =>
  typeof window !== 'undefined' && !!window.PublicKeyCredential
