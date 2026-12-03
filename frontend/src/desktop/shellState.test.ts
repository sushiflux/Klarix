import { afterEach, describe, expect, it } from 'vitest'
import { applyShellAttributes, getWindowState, isDesktopShell, resetShellState, setDesktopShell, setWindowState } from './shellState'
import { isBridgeEnabled } from './bridge'

class FakeElement {
  attrs = new Map<string, string>()
  setAttribute(k: string, v: string) { this.attrs.set(k, v) }
  removeAttribute(k: string) { this.attrs.delete(k) }
}

afterEach(() => resetShellState())

describe('shell attributes', () => {
  it('desktop: data-shell and the window state', () => {
    const el = new FakeElement()
    applyShellAttributes(el as unknown as HTMLElement, true, { maximized: true, active: false })
    expect(Object.fromEntries(el.attrs)).toEqual({ 'data-shell': 'desktop', 'data-window-maximized': 'true', 'data-window-active': 'false' })
  })

  it('browser: no attribute at all (the CSS of the program never matches)', () => {
    const el = new FakeElement()
    applyShellAttributes(el as unknown as HTMLElement, true, { maximized: false, active: true })
    applyShellAttributes(el as unknown as HTMLElement, false, { maximized: false, active: true })
    expect(el.attrs.size).toBe(0)
  })
})

describe('shell store', () => {
  it('starts as the browser and keeps the window state', () => {
    expect(isDesktopShell()).toBe(false)
    expect(getWindowState()).toEqual({ maximized: false, active: true })
    setWindowState({ maximized: true, active: false })
    expect(getWindowState()).toEqual({ maximized: true, active: false })
  })

  it('switching to desktop does not enable the bridge without the host object', () => {
    setDesktopShell(true)
    expect(isDesktopShell()).toBe(true)
    expect(isBridgeEnabled()).toBe(false)
  })
})
