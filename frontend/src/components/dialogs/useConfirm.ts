import { useContext } from 'react'
import { DialogContext, type DialogApi } from './dialogContext'

function useDialogs(): DialogApi {
  const ctx = useContext(DialogContext)
  if (!ctx) throw new Error('DialogProvider is missing: wrap the app in <DialogProvider> (done in main.tsx).')
  return ctx
}

/** const ok = await confirm({ title, message, confirmLabel, tone: 'danger' }) */
export const useConfirm = () => useDialogs().confirm

/** Own replacement for alert(): await inform({ title, message?, error?, tone? }) */
export const useInform = () => useDialogs().inform

export const useEnsureStepUp = () => useDialogs().ensureStepUp
