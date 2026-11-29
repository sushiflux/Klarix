import { useId, type FormEventHandler, type ReactNode } from 'react'
import { CheckCircle } from '@phosphor-icons/react'
import ReservedMessage from '../feedback/ReservedMessage'

interface SectionProps {
  /** Small icon in front of the heading. */
  icon: ReactNode
  title: ReactNode
  /** One line under the heading (what applies to the whole section). */
  note?: ReactNode
  /** Marks the section for the live helper (`useScreenHints`). */
  hint?: string
  /** Turns the panel into a form; the footer buttons then submit it. */
  onSubmit?: FormEventHandler<HTMLFormElement>
  /** Rows (`SettingsRow`) and, for a form, nothing else; a notice that needs room goes before the footer. */
  children: ReactNode
  /** Footer bar at the bottom right of the panel (`SettingsFooter`). A section without a save has none. */
  footer?: ReactNode
  className?: string
}

/**
 * One section of the personal settings: a small heading (icon, title, optional one-line note) and ONE full-width panel. Every panel of
 * every tab has the same left and right edge because nothing is placed side by side; the rows inside carry the layout. Styles: settings.css (`.cl-set-*`).
 */
export default function SettingsSection({ icon, title, note, hint, onSubmit, children, footer, className = '' }: SectionProps) {
  const headingId = useId()
  const inner = (
    <>
      {children}
      {footer}
    </>
  )
  return (
    <section className={`cl-set-section ${className}`.trim()} aria-labelledby={headingId} data-hint={hint}>
      <h2 className="cl-set-h" id={headingId}>{icon}<span>{title}</span></h2>
      {note && <p className="cl-set-note">{note}</p>}
      {onSubmit
        ? <form className="cl-set-panel" onSubmit={onSubmit} noValidate>{inner}</form>
        : <div className="cl-set-panel">{inner}</div>}
    </section>
  )
}

interface RowProps {
  label: ReactNode
  /** One line that says what the setting does. */
  description?: ReactNode
  /** Passes the label to a control that is not a `Field` (a `Field` brings its own, visually hidden here). */
  labelFor?: string
  children: ReactNode
  /** Tighter row for list items (passkeys). */
  compact?: boolean
  /** The control column holds text inputs: limited to a readable width. */
  fields?: boolean
}

/** One setting: label and one-line explanation on the left (about 40 %), the control on the right, starting at the same x in every row. */
export function SettingsRow({ label, description, labelFor, children, compact, fields }: RowProps) {
  return (
    <div className={`cl-set-row${compact ? ' cl-set-row--compact' : ''}${fields ? ' cl-set-row--fields' : ''}`}>
      <div className="cl-set-row-l">
        {labelFor
          ? <label className="cl-set-row-t" htmlFor={labelFor}>{label}</label>
          // A Field in the control column carries the same text as its own (visually hidden) label: the visible title is not read twice
          : <div className="cl-set-row-t" aria-hidden={fields || undefined}>{label}</div>}
        {description && <div className="cl-set-row-d">{description}</div>}
      </div>
      <div className="cl-set-row-c">{children}</div>
    </div>
  )
}

/** Block inside a panel that spans the full width (an expanded list). */
export function SettingsBlock({ children }: { children: ReactNode }) {
  return <div className="cl-set-block">{children}</div>
}

/** Notice inside a panel (a rare technical failure): full width, between the rows and the footer. */
export function SettingsNotice({ children }: { children: ReactNode }) {
  return <div className="cl-set-notice">{children}</div>
}

interface FooterProps {
  /** Left-aligned one-liner ("applies in your account on every device"). */
  note?: ReactNode
  /** Confirmation slot: its room is reserved for the longest text, so appearing or vanishing text moves nothing. */
  saved?: { show: boolean; text: string }
  children?: ReactNode
}

/** Footer bar of a section: optional note on the left, then the confirmation slot and the buttons at the bottom right. */
export function SettingsFooter({ note, saved, children }: FooterProps) {
  return (
    <div className="cl-set-foot">
      {note && <span className="cl-set-foot-note">{note}</span>}
      {saved && <SavedSlot show={saved.show} text={saved.text} />}
      {children}
    </div>
  )
}

export function SavedSlot({ show, text }: { show: boolean; text: string }) {
  return (
    <ReservedMessage reserve={[text]} lines={1}>
      {show && <span className="cl-msg cl-msg-success"><CheckCircle size={14} weight="fill" aria-hidden="true" /> {text}</span>}
    </ReservedMessage>
  )
}
