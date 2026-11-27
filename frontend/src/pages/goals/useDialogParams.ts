import { useCallback } from 'react'
import { useSearchParams } from 'react-router'
import { useUrlPatch } from '../../hooks/useUrlParams'

export interface DialogParams {
  /** Value of `?dialog=` (e.g. "new", "edit", "deposit") or null when no dialog is open. */
  dialog: string | null
  /** Id from the item parameter (e.g. `?goal=5`), null when absent or not a number. */
  id: number | null
  open: (dialog: string, id?: number) => void
  close: () => void
}

/**
 * The open dialog and the item it belongs to live in the URL (`?dialog=edit&goal=5`), so F5 keeps the exact view.
 * Both parameters are set in one navigation. Replace semantics: opening dialogs does not fill the browser history.
 */
export function useDialogParams(itemKey: string): DialogParams {
  const [params] = useSearchParams()
  const patchUrl = useUrlPatch()
  const dialog = params.get('dialog')
  const rawId = params.get(itemKey)
  const parsed = rawId === null ? NaN : Number(rawId)
  const id = Number.isInteger(parsed) ? parsed : null

  const open = useCallback(
    (next: string, nextId?: number) => patchUrl({ dialog: next, [itemKey]: nextId === undefined ? null : String(nextId) }),
    [itemKey, patchUrl],
  )
  const close = useCallback(() => patchUrl({ dialog: null, [itemKey]: null }), [itemKey, patchUrl])

  return { dialog, id, open, close }
}
