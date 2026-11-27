import { useCallback, useMemo, useRef, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { CheckCircle, Info, WarningCircle, Warning } from '@phosphor-icons/react'
import DialogShell from './DialogShell'
import StepUpDialog from './StepUpDialog'
import ErrorNotice from '../feedback/ErrorNotice'
import { DialogContext, type ConfirmOptions, type DialogApi, type InformOptions } from './dialogContext'

type Pending =
  | { id: number; kind: 'confirm'; options: ConfirmOptions; resolve: (ok: boolean) => void }
  | { id: number; kind: 'inform'; options: InformOptions; resolve: () => void }

/**
 * Hosts the promise-based dialogs: useConfirm(), useInform() and the step-up dialog. Requests are shown one after the other.
 * Mounted once in main.tsx.
 */
export function DialogProvider({ children }: { children: ReactNode }) {
  const { t } = useTranslation('dialogs')
  const [queue, setQueue] = useState<Pending[]>([])
  const [stepUpOpen, setStepUpOpen] = useState(false)
  const nextId = useRef(1)
  const stepUpResolvers = useRef<((ok: boolean) => void)[]>([])

  const confirm = useCallback(
    (options: ConfirmOptions) => new Promise<boolean>((resolve) => setQueue((q) => [...q, { id: nextId.current++, kind: 'confirm', options, resolve }])),
    [],
  )
  const inform = useCallback(
    (options: InformOptions) => new Promise<void>((resolve) => setQueue((q) => [...q, { id: nextId.current++, kind: 'inform', options, resolve }])),
    [],
  )
  const ensureStepUp = useCallback(
    () =>
      new Promise<boolean>((resolve) => {
        stepUpResolvers.current.push(resolve)
        setStepUpOpen(true)
      }),
    [],
  )

  const api = useMemo<DialogApi>(() => ({ confirm, inform, ensureStepUp }), [confirm, inform, ensureStepUp])

  const current = queue[0]
  const settle = (value: boolean) => {
    if (!current) return
    if (current.kind === 'confirm') current.resolve(value)
    else current.resolve()
    setQueue((q) => q.slice(1))
  }

  const finishStepUp = (ok: boolean) => {
    setStepUpOpen(false)
    const waiting = stepUpResolvers.current
    stepUpResolvers.current = []
    waiting.forEach((r) => r(ok))
  }

  return (
    <DialogContext.Provider value={api}>
      {children}
      {current?.kind === 'confirm' && <ConfirmView key={current.id} options={current.options} onResult={settle} />}
      {current?.kind === 'inform' && (
        <InformView key={current.id} options={current.options} onClose={() => settle(true)} closeLabelFallback={t('close')} />
      )}
      <StepUpDialog open={stepUpOpen} onDone={finishStepUp} />
    </DialogContext.Provider>
  )
}

function ConfirmView({ options, onResult }: { options: ConfirmOptions; onResult: (ok: boolean) => void }) {
  const { t } = useTranslation('dialogs')
  const danger = options.tone === 'danger'
  const cancelRef = useRef<HTMLButtonElement>(null)
  const confirmRef = useRef<HTMLButtonElement>(null)
  return (
    <DialogShell
      open
      onClose={() => onResult(false)}
      role="alertdialog"
      size="sm"
      title={options.title}
      // Destructive actions start on "Abbrechen", so a stray Enter never destroys anything.
      initialFocus={() => (danger ? cancelRef.current : confirmRef.current)}
      footer={
        <>
          <button ref={cancelRef} type="button" className="cl-btn cl-btn-ghost" onClick={() => onResult(false)}>
            {options.cancelLabel ?? t('cancel')}
          </button>
          <button ref={confirmRef} type="button" className={`cl-btn ${danger ? 'cl-btn-danger' : 'cl-btn-primary'}`} onClick={() => onResult(true)}>
            {options.confirmLabel}
          </button>
        </>
      }
    >
      <div className="cl-dialog-message">
        {danger ? <Warning className="cl-dialog-icon cl-dialog-icon--danger" size={22} weight="fill" aria-hidden /> : <Info className="cl-dialog-icon" size={22} weight="fill" aria-hidden />}
        <div className="cl-dialog-text">{options.message}</div>
      </div>
    </DialogShell>
  )
}

function InformView({ options, onClose, closeLabelFallback }: { options: InformOptions; onClose: () => void; closeLabelFallback: string }) {
  const tone = options.tone ?? (options.error ? 'error' : 'info')
  const Icon = tone === 'error' ? WarningCircle : tone === 'success' ? CheckCircle : Info
  return (
    <DialogShell
      open
      onClose={onClose}
      role="alertdialog"
      size="md"
      title={options.title}
      footer={
        <button type="button" className="cl-btn cl-btn-primary" onClick={onClose}>
          {options.closeLabel ?? closeLabelFallback}
        </button>
      }
    >
      {options.message && (
        <div className="cl-dialog-message">
          <Icon className={`cl-dialog-icon cl-dialog-icon--${tone}`} size={22} weight="fill" aria-hidden />
          <div className="cl-dialog-text">{options.message}</div>
        </div>
      )}
      {options.error !== undefined && <ErrorNotice error={options.error} />}
    </DialogShell>
  )
}
