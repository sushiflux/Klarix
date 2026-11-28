import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from 'axios'
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import i18n from '../i18n'
import { extractApiError } from './errors'

const config = { method: 'post', url: '/users', headers: new AxiosHeaders() } as InternalAxiosRequestConfig

function httpError(status: number, data: unknown, headers: Record<string, string> = {}): AxiosError {
  return new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, {}, { status, statusText: '', data, headers, config })
}

describe('extractApiError', () => {
  // The catalogue language follows the machine on first start (navigator.language), so the texts these tests read are pinned
  // here and the file passes the same on a German developer machine and on an English CI runner.
  beforeAll(() => i18n.changeLanguage('de'))
  afterAll(() => i18n.changeLanguage('de'))

  it('maps the server shape completely', () => {
    const e = extractApiError(
      httpError(400, { code: 'validation_failed', message: 'Eingaben prüfen.', errorId: '2B58BB35D8', details: 'System.X', fields: { name: 'Zu lang.', '': 'Kein JSON.' } }),
    )
    expect(e).toMatchObject({
      code: 'validation_failed', message: 'Eingaben prüfen.', errorId: '2B58BB35D8', details: 'System.X', status: 400,
      fields: { name: 'Zu lang.', '': 'Kein JSON.' }, method: 'POST', path: '/users',
    })
  })

  it('reads Retry-After of a 429', () => {
    const e = extractApiError(httpError(429, { code: 'rate_limited', message: 'Zu viele.' }, { 'retry-after': '42' }))
    expect(e.retryAfter).toBe(42)
  })

  it('does not trust a non-string field entry', () => {
    const e = extractApiError(httpError(400, { code: 'validation_failed', message: 'x', fields: { a: 'ok', b: 5 } }))
    expect(e.fields).toEqual({ a: 'ok' })
  })

  it('says "Server nicht erreichbar" without a response', () => {
    const net = new AxiosError('Network Error', 'ERR_NETWORK', config)
    const e = extractApiError(net)
    expect(e.code).toBe('network.unreachable')
    expect(e.message).toContain('nicht erreichbar')
  })

  it('says "Server not reachable" in English when the UI language is English', async () => {
    await i18n.changeLanguage('en')
    try {
      const e = extractApiError(new AxiosError('Network Error', 'ERR_NETWORK', config))
      expect(e.code).toBe('network.unreachable')
      expect(e.message).toContain('not reachable')
    } finally {
      await i18n.changeLanguage('de')
    }
  })

  it('maps a timeout', () => {
    const e = extractApiError(new AxiosError('timeout of 5000ms exceeded', 'ECONNABORTED', config))
    expect(e.code).toBe('network.timeout')
  })

  it('names the status for an answer in a foreign shape (proxy page)', () => {
    const e = extractApiError(httpError(502, '<html>Bad gateway</html>'))
    expect(e.code).toBe('http.502')
    expect(e.message).toContain('502')
    expect(e.message).not.toContain('<html>')
  })

  it('uses a short plain text answer', () => {
    expect(extractApiError(httpError(500, 'Upstream broke')).message).toBe('Upstream broke')
  })

  it('passes an ApiError through and maps Error and string', () => {
    const own = { code: 'x.y', message: 'm' }
    expect(extractApiError(own)).toBe(own)
    expect(extractApiError(new Error('boom'))).toMatchObject({ code: 'client.unknown', message: 'boom' })
    expect(extractApiError('plain')).toMatchObject({ code: 'client.unknown', message: 'plain' })
    expect(extractApiError(undefined).code).toBe('client.unknown')
  })
})
