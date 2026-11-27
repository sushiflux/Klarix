// Authenticator-app (TOTP) helpers over the API: switch it on for a user and sign in with a code, the way a second device would.
import { ApiClient, nextClientIp, type ApiResult } from './api.ts'
import { totpCode } from './totp.ts'

export interface TotpEnrolment {
  /** Base32 secret of the authenticator app (what the manual-entry key shows). */
  secret: string
  /** The ten recovery codes shown once after the confirmation. */
  recoveryCodes: string[]
}

/**
 * Switches the authenticator app on for the signed-in client: setup, then confirm with the code of `offset` steps (see totpCode). The default
 * is the PREVIOUS step, which leaves the current and the next one for the calls that follow in the same test.
 */
export async function enableTotp(client: ApiClient, offset = -1): Promise<TotpEnrolment> {
  const setup = await client.ok<{ manualEntryKey: string }>('POST', '/profile/2fa/setup')
  const confirmed = await client.ok<{ recoveryCodes: string[] }>('POST', '/profile/2fa/confirm', { code: totpCode(setup.manualEntryKey, offset) })
  return { secret: setup.manualEntryKey, recoveryCodes: confirmed.recoveryCodes }
}

/** A full sign-in of a user with the authenticator app: password first, then the code (or a recovery code). Own client address, fresh sign-in. */
export async function signInWithCode(username: string, password: string, code: string, worker: number): Promise<ApiResult> {
  const client = new ApiClient(nextClientIp(worker))
  const first = await client.call('POST', '/auth/login', { username, password })
  if (first.status !== 200 || !first.body?.twoFactorRequired) throw new Error(`password step of ${username} did not ask for a second factor: ${first.status} ${JSON.stringify(first.body)}`)
  return client.call('POST', '/auth/login/verify-2fa', { twoFactorToken: first.body.twoFactorToken, code })
}
