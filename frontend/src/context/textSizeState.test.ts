// @vitest-environment node
import { readFileSync } from 'node:fs'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const KEY = 'klarix_text_size'
let stored: Map<string, string>
let attribute: string | null
let onStorage: ((e: { key: string }) => void) | undefined

async function load(refuse = false) {
  vi.resetModules()
  const deny = () => { throw new Error('denied') }
  const area = {
    get length() { return stored.size },
    key: (i: number) => [...stored.keys()][i] ?? null,
    getItem: refuse ? deny : (k: string) => stored.get(k) ?? null,
    setItem: refuse ? deny : (k: string, v: string) => { stored.set(k, v) },
    removeItem: (k: string) => { stored.delete(k) },
  }
  vi.stubGlobal('localStorage', area)
  vi.stubGlobal('window', {
    localStorage: area, sessionStorage: area,
    addEventListener: (type: string, fn: typeof onStorage) => { if (type === 'storage') onStorage = fn },
  })
  vi.stubGlobal('document', { documentElement: { setAttribute: (name: string, value: string) => { if (name === 'data-text-size') attribute = value } } })
  return import('./textSizeState')
}

beforeEach(() => { stored = new Map(); attribute = null })
afterEach(() => vi.unstubAllGlobals())

describe('text size', () => {
  it('applies the stored step while the module loads, before anything is rendered', async () => {
    stored.set(KEY, 'xlarge')
    const m = await load()
    expect(attribute).toBe('xlarge')
    expect(m.getTextSize()).toBe('xlarge')
  })

  it.each(['', 'HUGE', '150', 'normal ', '{"a":1}', '__proto__'])('treats the stored value %j as normal', async (value) => {
    stored.set(KEY, value)
    const m = await load()
    expect(m.getTextSize()).toBe('normal')
    expect(attribute).toBe('normal')
  })

  it('applies and stores a new step at once and tells its listeners', async () => {
    const m = await load()
    const listener = vi.fn()
    const stop = m.subscribeTextSize(listener)
    m.setTextSize('huge')
    expect([attribute, stored.get(KEY), m.getTextSize(), listener.mock.calls.length]).toEqual(['huge', 'huge', 'huge', 1])
    stop()
    m.setTextSize('large')
    expect(listener).toHaveBeenCalledTimes(1)
  })

  it('works in memory when the storage is refused', async () => {
    const m = await load(true)
    expect(m.getTextSize()).toBe('normal')
    m.setTextSize('large')
    expect([attribute, m.getTextSize()]).toEqual(['large', 'large'])
  })

  it('follows a change made in another tab', async () => {
    const m = await load()
    stored.set(KEY, 'large')
    onStorage?.({ key: KEY })
    expect([attribute, m.getTextSize()]).toEqual(['large', 'large'])
  })

  it('has the same factors as the stylesheet', async () => {
    const { TEXT_SCALE, TEXT_SIZES } = await load()
    const css = readFileSync(new URL('../styles/tokens.css', import.meta.url), 'utf8')
    for (const size of TEXT_SIZES.filter((s) => s !== 'normal')) {
      const factor = new RegExp(`\\[data-text-size="${size}"\\]\\s*\\{ --ui-scale: ([\\d.]+)`).exec(css)?.[1]
      expect(Number(factor), size).toBe(TEXT_SCALE[size])
    }
  })
})
