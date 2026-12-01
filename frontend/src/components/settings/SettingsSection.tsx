import { useId, type FormEventHandler, type ReactNode } from 'react'
import { CheckCircle } from '@phosphor-icons/react'
import ReservedMessage from '../feedback/ReservedMessage'

// Section, panel, row and footer. The panel's "Leicht" look (borderless, card radius) is carried here as leicht: utilities; the
// lines between the panel's children, the heading icon, the confirmation slot in the footer and the visually hidden Field label
// stay in pages/settings/settings-page.css.
const SECTION = 'cl-set-section min-w-0'
const PANEL = 'cl-set-panel block min-w-0 overflow-hidden rounded-card [background:var(--c-surface)] [border:1px_solid_var(--c-border)] [box-shadow:var(--s-sm)] leicht:rounded-card leicht:[border-color:transparent] leicht:[box-shadow:none]'
// Row variants: normal, compact (list items), fields (text inputs start at the top) and both
const ROW = 'cl-set-row grid grid-cols-[40%_minmax(0,1fr)] gap-x-8 to-640:grid-cols-[minmax(0,1fr)] to-640:p-[0.875rem_1rem] to-640:min-h-0 items-center to-640:gap-y-[0.625rem] p-[0.875rem_1.5rem] min-h-[4.75rem]'
const ROW_COMPACT = 'cl-set-row cl-set-row--compact grid grid-cols-[40%_minmax(0,1fr)] gap-x-8 to-640:grid-cols-[minmax(0,1fr)] to-640:p-[0.875rem_1rem] to-640:min-h-0 items-center to-640:gap-y-[0.625rem] p-[0.5rem_1.5rem] min-h-16'
const ROW_FIELDS = 'cl-set-row cl-set-row--fields grid grid-cols-[40%_minmax(0,1fr)] gap-x-8 to-640:grid-cols-[minmax(0,1fr)] to-640:p-[0.875rem_1rem] to-640:min-h-0 [align-items:start] to-640:gap-y-1 p-[0.875rem_1.5rem] min-h-[4.75rem]'
const ROW_COMPACT_FIELDS = 'cl-set-row cl-set-row--compact cl-set-row--fields grid grid-cols-[40%_minmax(0,1fr)] gap-x-8 to-640:grid-cols-[minmax(0,1fr)] to-640:p-[0.875rem_1rem] to-640:min-h-0 [align-items:start] to-640:gap-y-1 p-[0.5rem_1.5rem] min-h-16'
const ROW_L = 'cl-set-row-l flex min-w-0 flex-col justify-center gap-[0.125rem]'
const ROW_L_FIELDS = 'cl-set-row-l flex min-w-0 flex-col justify-center gap-[0.125rem] min-h-[2.9rem] to-640:min-h-0'
const ROW_C = 'cl-set-row-c min-w-0 flex-wrap items-center gap-[0.625rem_0.75rem] flex'
// In a fields row the control column is a block (a Field starts at the top, its message room below it)
const ROW_C_FIELDS = 'cl-set-row-c min-w-0 flex-wrap items-center gap-[0.625rem_0.75rem] block'
const ROW_T = 'cl-set-row-t text-[0.875rem] text-text wrap-anywhere [font-weight:600]'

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
 * every tab has the same left and right edge because nothing is placed side by side; the rows inside carry the layout. Styles: pages/settings/settings-page.css (`.cl-set-*`).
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
    <section className={className ? `${SECTION} ${className}` : SECTION} aria-labelledby={headingId} data-hint={hint}>
      <h2 className="cl-set-h m-[0_0_0.625rem] flex items-center gap-[0.6rem] text-[1rem] text-heading [font-weight:600]" id={headingId}>{icon}<span>{title}</span></h2>
      {note && <p className="cl-set-note m-[-0.25rem_0_0.625rem] text-[0.85rem] text-text-3">{note}</p>}
      {onSubmit
        ? <form className={PANEL} onSubmit={onSubmit} noValidate>{inner}</form>
        : <div className={PANEL}>{inner}</div>}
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
  /** Invisible, inert stand-in that only holds the room of a row that is still loading (a direct child of the panel, so the lines stay). */
  ghost?: boolean
}

/** One setting: label and one-line explanation on the left (about 40 %), the control on the right, starting at the same x in every row. */
export function SettingsRow({ label, description, labelFor, children, compact, fields, ghost }: RowProps) {
  const base = compact ? (fields ? ROW_COMPACT_FIELDS : ROW_COMPACT) : fields ? ROW_FIELDS : ROW
  return (
    <div className={ghost ? `${base} invisible` : base} {...(ghost ? { 'aria-hidden': true, inert: true } : {})}>
      <div className={fields ? ROW_L_FIELDS : ROW_L}>
        {labelFor
          ? <label className={ROW_T} htmlFor={labelFor}>{label}</label>
          // A Field in the control column carries the same text as its own (visually hidden) label: the visible title is not read twice
          : <div className={ROW_T} aria-hidden={fields || undefined}>{label}</div>}
        {description && <div className="cl-set-row-d text-[0.8rem] text-text-3 [line-height:1.5] wrap-anywhere">{description}</div>}
      </div>
      <div className={fields ? ROW_C_FIELDS : ROW_C}>{children}</div>
    </div>
  )
}

/** Block inside a panel that spans the full width (an expanded list). */
export function SettingsBlock({ children }: { children: ReactNode }) {
  return <div className="cl-set-block p-[1rem_1.5rem_1.25rem] to-640:p-[0.75rem_1rem_1rem]">{children}</div>
}

/** Notice inside a panel (a rare technical failure): full width, between the rows and the footer. */
export function SettingsNotice({ children }: { children: ReactNode }) {
  return <div className="cl-set-notice p-[0.875rem_1.5rem] to-640:p-[0.75rem_1rem]">{children}</div>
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
    <div className="cl-set-foot flex min-h-[4.5rem] flex-wrap items-center justify-end gap-[0.625rem_0.875rem] p-[0.875rem_1.5rem] [background:var(--c-surface-2)] to-640:p-[0.75rem_1rem]">
      {note && <span className="cl-set-foot-note mr-auto text-[0.8rem] text-text-3">{note}</span>}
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
