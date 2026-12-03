import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  closeWindow, isBridgeEnabled, isHostAvailable, minimizeWindow, onWindowState, parseHostMessage, sendAppearance, sendReady,
  setBridgeEnabled, toggleMaximizeWindow,
} from './bridge'

type Listener = (event: { data: unknown }) => void

function installHost() {
  const listeners = new Set<Listener>()
  const postMessage = vi.fn()
  ;(globalThis as { chrome?: unknown }).chrome = {
    webview: {
      postMessage,
      addEventListener: (_t: string, l: Listener) => listeners.add(l),
      removeEventListener: (_t: string, l: Listener) => listeners.delete(l),
    },
  }
  return { postMessage, listeners, emit: (data: unknown) => listeners.forEach((l) => l({ data })) }
}

beforeEach(() => { setBridgeEnabled(false) })
afterEach(() => { delete (globalThis as { chrome?: unknown }).chrome; setBridgeEnabled(false) })

describe('bridge in a browser', () => {
  it('is a no-op: nothing is sent, nothing throws', () => {
    expect(isHostAvailable()).toBe(false)
    setBridgeEnabled(true)
    expect(isBridgeEnabled()).toBe(false)
    expect(sendReady()).toBe(false)
    expect(minimizeWindow()).toBe(false)
    expect(toggleMaximizeWindow()).toBe(false)
    expect(closeWindow()).toBe(false)
    expect(onWindowState(() => { throw new Error('never') })()).toBeUndefined()
  })

  it('a Chrome without webview (window.chrome exists) is not the program', () => {
    ;(globalThis as { chrome?: unknown }).chrome = { runtime: {} }
    expect(isHostAvailable()).toBe(false)
  })
})

describe('bridge in the program window', () => {
  it('sends nothing until the edition boot switched it on (edition server stays silent)', () => {
    const h = installHost()
    expect(isHostAvailable()).toBe(true)
    expect(sendReady()).toBe(false)
    expect(h.postMessage).not.toHaveBeenCalled()
  })

  it('posts versioned messages of the contract', () => {
    const h = installHost()
    setBridgeEnabled(true)
    expect(sendReady()).toBe(true)
    minimizeWindow(); toggleMaximizeWindow(); closeWindow()
    expect(h.postMessage.mock.calls.map((c) => c[0])).toEqual([
      { v: 1, type: 'shell.ready' },
      { v: 1, type: 'window.minimize' },
      { v: 1, type: 'window.toggleMaximize' },
      { v: 1, type: 'window.close' },
    ])
  })

  it('appearance carries theme, language and two #RRGGBB colours; a bad colour is never sent', () => {
    const h = installHost()
    setBridgeEnabled(true)
    expect(sendAppearance({ theme: 'dark', language: 'de', topbar: '#161B22', border: '#30363D' })).toBe(true)
    expect(h.postMessage).toHaveBeenCalledWith({ v: 1, type: 'shell.appearance', theme: 'dark', language: 'de', topbar: '#161B22', border: '#30363D' })
    expect(sendAppearance({ theme: 'light', language: 'en', topbar: 'rgb(1,2,3)', border: '#30363D' })).toBe(false)
    expect(sendAppearance({ theme: 'light', language: 'en', topbar: '#FFF', border: '#30363D' })).toBe(false)
    expect(h.postMessage).toHaveBeenCalledTimes(1)
  })

  it('delivers window.state to the listener and stops after unsubscribe', () => {
    const h = installHost()
    const seen: unknown[] = []
    const off = onWindowState((s) => seen.push(s))
    h.emit({ v: 1, type: 'window.state', maximized: true, active: false })
    h.emit(JSON.stringify({ v: 1, type: 'window.state', maximized: false, active: true }))
    off()
    h.emit({ v: 1, type: 'window.state', maximized: true, active: true })
    expect(seen).toEqual([{ maximized: true, active: false }, { maximized: false, active: true }])
    expect(h.listeners.size).toBe(0)
  })
})

describe('parseHostMessage', () => {
  it.each([
    [null], [undefined], [42], ['not json'], ['[]'], [{}],
    [{ v: 2, type: 'window.state', maximized: true, active: true }],
    [{ v: 1, type: 'window.other', maximized: true, active: true }],
    [{ v: 1, type: 'window.state', maximized: 'yes', active: true }],
    [{ v: 1, type: 'window.state', maximized: true }],
  ])('drops %j', (data) => {
    expect(parseHostMessage(data)).toBeNull()
  })

  it('accepts the exact shape', () => {
    expect(parseHostMessage({ v: 1, type: 'window.state', maximized: false, active: true })).toEqual({ maximized: false, active: true })
  })
})
