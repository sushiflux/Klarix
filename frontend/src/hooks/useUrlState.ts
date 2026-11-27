import { useCallback } from 'react'
import { useSearchParams } from 'react-router'
import { useUrlPatch } from './useUrlParams'

/**
 * State kept in ONE query parameter (?tab=..., ?view=...), so F5 keeps the exact view. The default value is not written to the URL.
 * Replace semantics: switching tabs does not fill the browser history. The setter works on the live address, so several setters
 * (of this or another hook) called in the same tick do not overwrite each other. To change several keys at once, `useUrlParams` is
 * the better fit (one patch, one navigation).
 */
export function useUrlState(key: string, defaultValue: string): [string, (next: string) => void] {
  const [params] = useSearchParams()
  const patch = useUrlPatch()
  const value = params.get(key) ?? defaultValue
  const set = useCallback(
    (next: string) => patch({ [key]: next === defaultValue ? null : next }),
    [key, defaultValue, patch],
  )
  return [value, set]
}
