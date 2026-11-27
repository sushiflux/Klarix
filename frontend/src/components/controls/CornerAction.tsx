import { Trash, X } from '@phosphor-icons/react'

interface Props {
  /** "delete" on cards, tiles and list items (trash can); "close" on windows, dialogs and overlays (X). */
  kind: 'delete' | 'close'
  /** Names the object, e.g. "Konto „Girokonto“ löschen" or "Dialog schließen". */
  label: string
  onClick: () => void
  disabled?: boolean
}

/**
 * The one action that removes a card or closes a window, sitting in a notch cut out of the parent's top-right corner.
 * The parent element carries the class `cl-notched`; this button is its direct child (styles in styles/blocks.css, section
 * "Corner action in a notch"). Filled destructive red with a light icon for both kinds, 48 px target, visible focus ring.
 * The action then does not appear a second time in the card's action row. Elements too small for a notch (rows, chips, narrow
 * tiles) keep a frameless icon button instead.
 */
export default function CornerAction({ kind, label, onClick, disabled }: Props) {
  return (
    <button
      type="button"
      className={`cl-corner-action cl-corner-action--${kind}`}
      aria-label={label}
      onClick={onClick}
      disabled={disabled}
    >
      {kind === 'delete' ? <Trash size={20} weight="regular" aria-hidden /> : <X size={20} weight="regular" aria-hidden />}
    </button>
  )
}
