import { useRef, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Info, Warning } from '@phosphor-icons/react'
import DialogShell from '../dialogs/DialogShell'

interface Props {
  message: ReactNode
  onConfirm: () => void
  onCancel: () => void
  /** The action named on the button. Default: "Löschen" / "Delete". */
  confirmLabel?: string
  title?: string
  cancelLabel?: string
  /** Default 'danger' (all current call sites delete something). */
  tone?: 'danger' | 'default'
}

/**
 * Props-based confirmation (old API, still used by the existing pages). New code uses `useConfirm()`.
 * alertdialog, focus on "Abbrechen" for destructive actions, Esc and backdrop cancel, focus trap, reduced motion (see DialogShell).
 */
export default function ConfirmDialog({ message, onConfirm, onCancel, confirmLabel, title, cancelLabel, tone = 'danger' }: Props) {
  const { t } = useTranslation('dialogs')
  const cancelRef = useRef<HTMLButtonElement>(null)
  const confirmRef = useRef<HTMLButtonElement>(null)
  const danger = tone === 'danger'

  return (
    <DialogShell
      open
      onClose={onCancel}
      role="alertdialog"
      size="sm"
      title={title ?? t('confirmTitle')}
      initialFocus={() => (danger ? cancelRef.current : confirmRef.current)}
      footer={
        <>
          <button ref={cancelRef} type="button" className="cl-btn cl-btn-ghost" onClick={onCancel}>{cancelLabel ?? t('cancel')}</button>
          <button ref={confirmRef} type="button" className={`cl-btn ${danger ? 'cl-btn-danger' : 'cl-btn-primary'}`} onClick={onConfirm}>
            {confirmLabel ?? t('delete')}
          </button>
        </>
      }
    >
      <div className="cl-dialog-message">
        {danger ? <Warning className="cl-dialog-icon cl-dialog-icon--danger" size={22} weight="fill" aria-hidden /> : <Info className="cl-dialog-icon" size={22} weight="fill" aria-hidden />}
        <div className="cl-dialog-text">{message}</div>
      </div>
    </DialogShell>
  )
}
