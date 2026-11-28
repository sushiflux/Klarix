import { KEY_PREFIX, LegacyKeyPrefix } from './prefix'

// One-time move of the storage keys written before the rename (LegacyKeyPrefix) to the new prefix "klarix_". keys.ts imports this module,
// and every storage reader imports keys.ts, so it runs before the first read regardless of how the bundler orders its chunks. A value is
// copied only when the new key is still empty, then the old key is removed, so a user stays signed in and keeps theme, language and the
// other preferences. It runs once per page load (guard below). Removal: at least 12 months after the first release with the new name.

function migrateArea(area: Storage): void {
  const legacy: string[] = []
  for (let i = 0; i < area.length; i++) {
    const key = area.key(i)
    if (key && key.startsWith(LegacyKeyPrefix)) legacy.push(key)
  }
  for (const oldKey of legacy) {
    try {
      const newKey = KEY_PREFIX + oldKey.slice(LegacyKeyPrefix.length)
      const value = area.getItem(oldKey)
      if (value !== null && area.getItem(newKey) === null) area.setItem(newKey, value)
      area.removeItem(oldKey)
    } catch {
      // storage refused or full: keep going with the next key
    }
  }
}

let done = false

export function migrateLegacyKeys(): void {
  if (done) return
  done = true
  for (const name of ['localStorage', 'sessionStorage'] as const) {
    try {
      migrateArea(window[name])
    } catch {
      // storage not available (private mode, blocked): nothing to migrate
    }
  }
}

migrateLegacyKeys()
