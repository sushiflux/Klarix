import { Landmark } from 'lucide-react'

interface Props {
  /** Name of the account the card's item belongs to. */
  name: string
  /** Spoken prefix for assistive technology ("Konto"), the visible line shows the small bank icon instead. */
  label: string
}

/** The discreet account line of a goal or loan card, in the style of the card's other note lines (`.cl-card-note`). */
export default function AccountNote({ name, label }: Props) {
  return (
    <div className="cl-card-note cl-card-account flex items-start gap-1">
      <Landmark size={12} className="mt-[0.2em] shrink-0" aria-hidden />
      <span><span className="cl-sr-only">{label}: </span>{name}</span>
    </div>
  )
}
