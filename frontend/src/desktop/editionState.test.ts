import { describe, expect, it } from 'vitest'
import { AxiosError, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios'
import { BOOT_RETRY_DELAYS_MS, bootFromError, bootFromVersion, bootWithRetry, isInProgram, SERVER_EDITION } from './editionState'

const axiosError = (status: number, data: unknown) =>
  new AxiosError('failed', 'ERR_BAD_REQUEST', { url: '/version' } as InternalAxiosRequestConfig, null, { status, data, headers: {}, statusText: '', config: {} as InternalAxiosRequestConfig } as AxiosResponse)

describe('bootFromVersion', () => {
  it('server edition: an answer without the field (older backend) is the server', () => {
    expect(bootFromVersion({})).toEqual({ status: 'ready', info: SERVER_EDITION })
    expect(bootFromVersion({ edition: 'server' })).toEqual({ status: 'ready', info: SERVER_EDITION })
  })

  it('desktop edition: passkeys stay on unless the server says false', () => {
    expect(bootFromVersion({ edition: 'desktop' })).toEqual({ status: 'ready', info: { edition: 'desktop', desktop: true, passkeys: true } })
    expect(bootFromVersion({ edition: 'desktop', passkeys: false })).toEqual({ status: 'ready', info: { edition: 'desktop', desktop: true, passkeys: false } })
  })

  it('the passkey flag never changes the server edition', () => {
    expect(bootFromVersion({ edition: 'server', passkeys: false })).toEqual({ status: 'ready', info: SERVER_EDITION })
  })
})

describe('bootFromError', () => {
  it('403 desktop.access_denied shows the access-denied page with the server text', () => {
    const state = bootFromError(axiosError(403, { code: 'desktop.access_denied', message: 'Diese Anfrage kam nicht aus dem Klarix-Fenster.' }))
    expect(state).toEqual({ status: 'denied', message: 'Diese Anfrage kam nicht aus dem Klarix-Fenster.' })
  })

  it.each([
    ['server down (no answer)', new AxiosError('Network Error', 'ERR_NETWORK')],
    ['proxy error', axiosError(502, '<html>Bad gateway</html>')],
    ['another 403', axiosError(403, { code: 'host.not_allowed', message: 'x' })],
  ])('%s falls back to the server edition (the status layer owns the message)', (_n, err) => {
    expect(bootFromError(err)).toEqual({ status: 'ready', info: SERVER_EDITION })
  })
})

describe('bootWithRetry', () => {
  const noSleep = () => Promise.resolve()
  const desktopVersion = { edition: 'desktop', passkeys: false } as const

  it('inside the program window a failed request is repeated until it answers', async () => {
    let calls = 0
    const load = () => (++calls < 3 ? Promise.reject(new AxiosError('Network Error', 'ERR_NETWORK')) : Promise.resolve(desktopVersion as never))
    const state = await bootWithRetry(load, { hostAvailable: true, sleep: noSleep })
    expect(calls).toBe(3)
    expect(state).toEqual({ status: 'ready', info: { edition: 'desktop', desktop: true, passkeys: false } })
  })

  it('waits longer between the attempts (backoff) and gives up after the last delay', async () => {
    const waits: number[] = []
    let calls = 0
    const load = () => { calls++; return Promise.reject(axiosError(503, 'unavailable')) }
    const state = await bootWithRetry(load, { hostAvailable: true, delaysMs: BOOT_RETRY_DELAYS_MS, sleep: (ms) => { waits.push(ms); return Promise.resolve() } })
    expect(waits).toEqual([...BOOT_RETRY_DELAYS_MS])
    expect(calls).toBe(BOOT_RETRY_DELAYS_MS.length + 1)
    expect([...waits].sort((a, b) => a - b)).toEqual(waits)
    expect(state).toEqual({ status: 'ready', info: SERVER_EDITION })
  })

  it('a browser (no host object) falls back at once without retrying', async () => {
    let calls = 0
    const state = await bootWithRetry(() => { calls++; return Promise.reject(new AxiosError('Network Error', 'ERR_NETWORK')) }, { hostAvailable: false, sleep: noSleep })
    expect(calls).toBe(1)
    expect(state).toEqual({ status: 'ready', info: SERVER_EDITION })
  })

  it('403 desktop.access_denied is an answer and is never repeated', async () => {
    let calls = 0
    const state = await bootWithRetry(() => { calls++; return Promise.reject(axiosError(403, { code: 'desktop.access_denied', message: 'No.' })) }, { hostAvailable: true, sleep: noSleep })
    expect(calls).toBe(1)
    expect(state).toEqual({ status: 'denied', message: 'No.' })
  })

  it('stops when the provider is gone', async () => {
    let calls = 0
    await bootWithRetry(() => { calls++; return Promise.reject(new AxiosError('x', 'ERR_NETWORK')) }, { hostAvailable: true, sleep: noSleep, alive: () => false })
    expect(calls).toBe(1)
  })
})

describe('isInProgram', () => {
  const denied = { status: 'denied', message: 'x' } as const
  const ready = (desktop: boolean) => ({ status: 'ready', info: { edition: desktop ? 'desktop' : 'server', desktop, passkeys: true } }) as const

  it('the access-denied page gets the window frame only inside the program window', () => {
    expect(isInProgram(denied, true)).toBe(true)
    expect(isInProgram(denied, false)).toBe(false)
  })

  it('a ready desktop edition is the program, a server edition and the loading state are not', () => {
    expect(isInProgram(ready(true), false)).toBe(true)
    expect(isInProgram(ready(false), true)).toBe(false)
    expect(isInProgram({ status: 'loading' }, true)).toBe(false)
  })
})
