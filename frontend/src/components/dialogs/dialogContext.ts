import { createContext, type ReactNode } from 'react'

export interface ConfirmOptions {
  title: string
  /** What happens, what is affected, what stays, whether it can be undone. */
  message: ReactNode
  /** The action named on the button ("Löschen", never "OK"). */
  confirmLabel: string
  cancelLabel?: string
  tone?: 'danger' | 'default'
}

export interface InformOptions {
  title: string
  message?: ReactNode
  /** Anything thrown: shown as the shared error notice (headline, details, copy). */
  error?: unknown
  closeLabel?: string
  tone?: 'info' | 'error' | 'success'
}

export interface DialogApi {
  confirm: (options: ConfirmOptions) => Promise<boolean>
  inform: (options: InformOptions) => Promise<void>
  /** Resolves true once a valid step-up token exists, false when the user cancelled. */
  ensureStepUp: () => Promise<boolean>
}

export const DialogContext = createContext<DialogApi | null>(null)
