import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from 'axios'
import { describe, expect, it } from 'vitest'
import { extractApiError } from '../api/errors'
import { buildErrorReport } from '../components/feedback/errorReport'
import { loginErrorTitleKey, PASSKEY_ONLY_CODE } from './loginError'

const config = { method: 'post', url: '/auth/login', headers: new AxiosHeaders() } as InternalAxiosRequestConfig
const MESSAGE = 'Dieses Konto ist nur mit einem Passkey oder Sicherheitsschlüssel als zweitem Faktor geschützt. Passkeys funktionieren im Windows-Programm nicht, deshalb ist die Anmeldung hier gesperrt. So geht es weiter: Melde dich dort an, wo Passkeys funktionieren, und richte zusätzlich eine Authenticator-App ein. Oder bitte einen Administrator, die Zwei-Faktor-Anmeldung dieses Kontos zurückzusetzen.'
const passkeyOnly = () => new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, {}, {
  status: 403, statusText: '', headers: {}, config, data: { code: PASSKEY_ONLY_CODE, message: MESSAGE, errorId: 'AB12CD34EF' },
})

describe('sign-in with a passkey-only account in the program', () => {
  it('keeps the server message complete and unchanged, with its code', () => {
    const e = extractApiError(passkeyOnly())
    expect(e.code).toBe('auth.passkey_only_unavailable')
    expect(e.message).toBe(MESSAGE)
    expect(e.status).toBe(403)
  })

  it('has its own headline on the sign-in step, the usual one for other failures', () => {
    expect(loginErrorTitleKey('login', passkeyOnly())).toBe('login.passkeyOnlyFailed')
    const wrongPassword = new AxiosError('x', 'ERR_BAD_REQUEST', config, {}, { status: 401, statusText: '', headers: {}, config, data: { code: 'auth.invalid_credentials', message: 'Falsch.' } })
    expect(loginErrorTitleKey('login', wrongPassword)).toBe('login.failed')
    expect(loginErrorTitleKey('twofactor', passkeyOnly())).toBe('login.codeFailed')
    expect(loginErrorTitleKey('setup', passkeyOnly())).toBe('login.setupFailed')
  })

  it('the copied report holds the whole message, the code and the error id', () => {
    const report = buildErrorReport(extractApiError(passkeyOnly()), 'Anmeldung nicht möglich')
    expect(report).toContain(MESSAGE)
    expect(report).toContain('auth.passkey_only_unavailable')
    expect(report).toContain('AB12CD34EF')
  })
})
