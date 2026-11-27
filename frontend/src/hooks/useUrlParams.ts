import { useCallback } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { patchSearch, type UrlPatch } from './urlPatch'

export interface UrlPatchOptions {
  /** Replace the history entry (default). `false` pushes a new entry, so the back button undoes the change. */
  replace?: boolean
}

/**
 * Changes any number of query parameters in ONE navigation. The patch is applied to the live address (`window.location`), not to the
 * search string of the last render, so two calls in the same tick (or a call right after another setter) never overwrite each other.
 * A value of null or '' removes the key.
 */
export function useUrlPatch(): (patch: UrlPatch, options?: UrlPatchOptions) => void {
  const navigate = useNavigate()
  return useCallback(
    (patch, options) => {
      navigate({ pathname: window.location.pathname, search: patchSearch(window.location.search, patch) }, { replace: options?.replace ?? true })
    },
    [navigate],
  )
}

/**
 * Several query parameters of one view (?tab=..., ?dialog=..., ?id=...) read together and changed together in ONE navigation.
 * A value equal to its default (usually the empty string) is not written to the URL, so F5 keeps the exact view and the history
 * is not filled with tab switches. Pass a module-level constant as `defaults` so the setter keeps a stable identity.
 */
export function useUrlParams<K extends string>(defaults: Record<K, string>): [Record<K, string>, (patch: UrlPatch<K>, options?: UrlPatchOptions) => void] {
  const location = useLocation()
  const navigate = useNavigate()
  const current = new URLSearchParams(location.search)

  const values = {} as Record<K, string>
  for (const key of Object.keys(defaults) as K[]) values[key] = current.get(key) ?? defaults[key]

  const set = useCallback(
    (patch: UrlPatch<K>, options?: UrlPatchOptions) => {
      navigate(
        { pathname: window.location.pathname, search: patchSearch(window.location.search, patch, defaults) },
        { replace: options?.replace ?? true },
      )
    },
    [navigate, defaults],
  )

  return [values, set]
}
