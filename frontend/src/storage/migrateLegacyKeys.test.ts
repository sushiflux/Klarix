// @vitest-environment node
import { LegacyKeyPrefix } from './prefix'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

class MemoryStorage implements Storage {
  private map = new Map<string, string>()
  get length() { return this.map.size }
  clear() { this.map.clear() }
  getItem(k: string) { return this.map.has(k) ? this.map.get(k)! : null }
  key(i: number) { return [...this.map.keys()][i] ?? null }
  removeItem(k: string) { this.map.delete(k) }
  setItem(k: string, v: string) { this.map.set(k, String(v)) }
}

let local: MemoryStorage
let session: MemoryStorage

async function run() {
  vi.resetModules()
  const mod = await import('./migrateLegacyKeys')
  mod.migrateLegacyKeys()
}

beforeEach(() => {
  local = new MemoryStorage()
  session = new MemoryStorage()
  vi.stubGlobal('window', { localStorage: local, sessionStorage: session })
})
afterEach(() => vi.unstubAllGlobals())

describe('migrateLegacyKeys', () => {
  it('copies old keys to the new prefix and removes them', async () => {
    local.setItem(LegacyKeyPrefix + 'token', 'T')
    local.setItem(LegacyKeyPrefix + 'theme', 'dark')
    session.setItem(LegacyKeyPrefix + 'return_to', '/accounts')
    await run()
    expect(local.getItem('klarix_token')).toBe('T')
    expect(local.getItem('klarix_theme')).toBe('dark')
    expect(session.getItem('klarix_return_to')).toBe('/accounts')
    expect(local.getItem(LegacyKeyPrefix + 'token')).toBeNull()
    expect(session.getItem(LegacyKeyPrefix + 'return_to')).toBeNull()
  })

  it('never overwrites an existing new key', async () => {
    local.setItem(LegacyKeyPrefix + 'theme', 'dark')
    local.setItem('klarix_theme', 'light')
    await run()
    expect(local.getItem('klarix_theme')).toBe('light')
    expect(local.getItem(LegacyKeyPrefix + 'theme')).toBeNull()
  })

  it('keeps the rest of a key that contains a colon', async () => {
    local.setItem(LegacyKeyPrefix + 'announcement_dismissed:Wartung: heute', '1')
    await run()
    expect(local.getItem('klarix_announcement_dismissed:Wartung: heute')).toBe('1')
  })

  it('leaves unrelated keys alone', async () => {
    local.setItem('other_key', 'x')
    await run()
    expect(local.getItem('other_key')).toBe('x')
  })

  it('survives a storage that throws', async () => {
    const broken = {
      get length(): number { throw new Error('denied') },
    }
    vi.stubGlobal('window', { localStorage: broken, sessionStorage: session })
    session.setItem(LegacyKeyPrefix + 'return_to', '/x')
    await expect(run()).resolves.toBeUndefined()
    expect(session.getItem('klarix_return_to')).toBe('/x')
  })

  it('importing keys.ts migrates before a reader runs', async () => {
    local.setItem(LegacyKeyPrefix + 'lang', 'en')
    vi.resetModules()
    // A reader (like i18n) imports keys.ts first and reads right away
    const { STORAGE_KEYS } = await import('./keys')
    expect(local.getItem(STORAGE_KEYS.lang)).toBe('en')
    expect(local.getItem(LegacyKeyPrefix + 'lang')).toBeNull()
  })
})
