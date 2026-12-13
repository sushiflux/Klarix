import { type ReactNode, useId, useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { focusableIn, useDialogBehavior } from '../../hooks/useDialogBehavior'
import CornerAction from '../controls/CornerAction'
import { useRunningWork } from '../../desktop/runningWork'

interface Props {
  title: string
  onClose: () => void
  children: ReactNode
  width?: string
}

/**
 * Shared window for forms and content. It does not close on a backdrop click (project decision: no accidental loss of typed data);
 * Esc and the X close it. Esc only reaches the topmost dialog, the focus is trapped inside and returns to the opener on close.
 * The X is the corner action of the window: it forms the top-right corner of the window (parent class `cl-tabbed`; the action is
 * a child of the header, so it stretches to the header's height and ends exactly on the header line) and its label names the window.
 */
export default function Modal({ title, onClose, children, width = '480px' }: Props) {
  const { t } = useTranslation('shared')
  const cardRef = useRef<HTMLDivElement>(null)
  const bodyRef = useRef<HTMLDivElement>(null)
  const titleId = useId()

  // An open form window is unsaved input for the restart of a program update (a no-op registry in the server edition)
  useRunningWork(true, title)

  // First field of the form gets the focus (not the close button), the way a form is meant to be started
  useDialogBehavior(cardRef, { onClose, initialFocus: () => (bodyRef.current ? focusableIn(bodyRef.current)[0] : null) })

  return (
    <div className="cl-modal-overlay">
      <div
        ref={cardRef}
        className="cl-modal cl-tabbed"
        style={{ maxWidth: width }}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="cl-modal-header">
          <span id={titleId} className="cl-modal-title">{title}</span>
          <CornerAction kind="close" label={t('modal.close', { title })} onClick={onClose} />
        </div>
        <div ref={bodyRef} className="cl-modal-body">{children}</div>
      </div>
    </div>
  )
}
