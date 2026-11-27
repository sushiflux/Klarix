/**
 * Pure part of the URL state hooks: applies a patch to a query string. Kept free of React so it can be tested without a DOM.
 *
 * A patch value of `null`, `undefined` or the empty string removes the key; a value equal to the key's default is not written
 * either (the default is what an absent key means).
 */
export type UrlPatch<K extends string = string> = Partial<Record<K, string | null | undefined>>

export function patchSearch<K extends string>(search: string, patch: UrlPatch<K>, defaults?: Partial<Record<K, string>>): string {
  const next = new URLSearchParams(search)
  for (const [key, value] of Object.entries(patch) as [K, string | null | undefined][]) {
    if (value == null || value === '' || value === defaults?.[key]) next.delete(key)
    else next.set(key, value)
  }
  const out = next.toString()
  return out ? `?${out}` : ''
}
