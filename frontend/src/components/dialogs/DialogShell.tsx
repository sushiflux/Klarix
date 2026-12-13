import { useId, useRef, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { AnimatePresence, motion } from 'motion/react'
import { useTranslation } from 'react-i18next'
import CornerAction from '../controls/CornerAction'
import { focusableIn, useDialogBehavior } from '../../hooks/useDialogBehavior'

export interface DialogShellProps {
  open: boolean
  onClose: () => void
  title: ReactNode
  children?: ReactNode
  /** Buttons row; stays visible while the body scrolls. */
  footer?: ReactNode
  role?: 'dialog' | 'alertdialog'
  size?: 'sm' | 'md' | 'lg'
  /** Element that gets the focus first (default: the first focusable element). */
  initialFocus?: () => HTMLElement | null | undefined
  /** Backdrop click cancels (default true). */
  closeOnBackdrop?: boolean
  /** Hides the X in the header. */
  hideClose?: boolean
  className?: string
}

/**
 * Shared frame of our own dialogs: portal, overlay, card anchored near the top (its height may change, so it is not centred
 * vertically), scrolling body, footer slot, focus trap, Esc and backdrop cancel on the topmost dialog only.
 */
export default function DialogShell(props: DialogShellProps) {
  return createPortal(<AnimatePresence>{props.open && <ShellInner key="dialog" {...props} />}</AnimatePresence>, document.body)
}

function ShellInner({ onClose, title, children, footer, role = 'dialog', size = 'md', initialFocus, closeOnBackdrop = true, hideClose, className = '' }: DialogShellProps) {
  const { t } = useTranslation('dialogs')
  const cardRef = useRef<HTMLDivElement>(null)
  const pressedOnBackdrop = useRef(false)
  const titleId = useId()
  const bodyId = useId()

  // Default focus: the first field or control of the body, else the main button of the footer (not the X)
  const defaultFocus = () => {
    const card = cardRef.current
    if (!card) return null
    const body = card.querySelector<HTMLElement>('.cl-dialog-body')
    const footer = card.querySelector<HTMLElement>('.cl-dialog-footer')
    return (body ? focusableIn(body)[0] : undefined) ?? (footer ? focusableIn(footer).pop() : undefined)
  }

  useDialogBehavior(cardRef, { onClose, initialFocus: initialFocus ?? defaultFocus })

  return (
    <motion.div
      className="cl-dialog-overlay"
      initial={{ opacity: 0 }}
      animate={{ opacity: 1 }}
      exit={{ opacity: 0 }}
      transition={{ duration: 0.15 }}
      onPointerDown={(e) => {
        pressedOnBackdrop.current = e.target === e.currentTarget
      }}
      onPointerUp={(e) => {
        // Both press and release on the backdrop: a text selection that ends outside the card does not close the dialog.
        if (closeOnBackdrop && pressedOnBackdrop.current && e.target === e.currentTarget) onClose()
        pressedOnBackdrop.current = false
      }}
    >
      <motion.div
        ref={cardRef}
        className={`cl-dialog cl-dialog--${size}${hideClose ? '' : ' cl-tabbed'} ${className}`.trim()}
        role={role}
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={bodyId}
        initial={{ opacity: 0, y: 14, scale: 0.98 }}
        animate={{ opacity: 1, y: 0, scale: 1 }}
        exit={{ opacity: 0, y: 8, scale: 0.99 }}
        transition={{ type: 'spring', stiffness: 520, damping: 34 }}
      >
        <div className="cl-dialog-header">
          <h2 id={titleId} className="cl-dialog-title">{title}</h2>
          {!hideClose && <CornerAction kind="close" label={t('close')} onClick={onClose} />}
        </div>
        <div id={bodyId} className="cl-dialog-body">{children}</div>
        {footer && <div className="cl-dialog-footer">{footer}</div>}
      </motion.div>
    </motion.div>
  )
}
