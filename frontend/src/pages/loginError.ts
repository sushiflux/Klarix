import { extractApiError } from '../api/errors'

export type LoginMode = 'login' | 'twofactor' | 'setup' | string

/** The code the Windows program answers with (403) when the only second factor of the account is a passkey. */
export const PASSKEY_ONLY_CODE = 'auth.passkey_only_unavailable'

/** The i18n key (namespace "frame") of the headline above the message of a failed sign-in step. The message itself is the server's, unchanged. */
export function loginErrorTitleKey(mode: LoginMode, error: unknown): string {
  if (mode === 'setup') return 'login.setupFailed'
  if (mode === 'twofactor') return 'login.codeFailed'
  return extractApiError(error).code === PASSKEY_ONLY_CODE ? 'login.passkeyOnlyFailed' : 'login.failed'
}
