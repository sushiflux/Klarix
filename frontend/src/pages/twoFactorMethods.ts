// Which second-factor methods a screen may offer. The Windows program answers `passkeys: false` (GET /api/version): enrolment would end
// in 404 desktop.not_available there, so the option is not shown at all and an old `?method=webauthn` in the URL falls back to the app.

export type TwoFactorMethod = 'totp' | 'webauthn'

export const twoFactorMethods = (passkeys: boolean): TwoFactorMethod[] => (passkeys ? ['totp', 'webauthn'] : ['totp'])

/** The method shown for the `method` URL value: unknown values and a hidden passkey option give the authenticator app. */
export const effectiveTwoFactorMethod = (param: string, passkeys: boolean): TwoFactorMethod =>
  param === 'webauthn' && passkeys ? 'webauthn' : 'totp'
