import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { useTranslation } from 'react-i18next'
import { Info } from 'lucide-react'
import Tip from '../Layout/Tip'
import UpdateMark from './UpdateMark'
import { useUpdateIndicator } from './useUpdateIndicator'
import type { UpdateUi } from './updateState'

interface Props {
  /** The glyph. Default: the "i" (lucide Info). A merged help button passes its own glyph and label. */
  children?: ReactNode
  /** What the button is, without the state: default "Info". The state is appended ("Info · Update verfügbar"). */
  label?: string
  /** Link target (renders a router Link); without it a button with `onClick`. */
  to?: string
  onClick?: () => void
  /** The page this icon opens is the one on display (accent line below, aria-current). */
  current?: boolean
  tipSide?: 'right' | 'bottom' | 'top'
  /** Extra attributes of the element, e.g. aria-expanded for a button that opens a menu or data-hint for the live helper. */
  buttonProps?: Record<string, string | boolean | undefined>
  /** Show this state instead of the real one (the demo gallery). */
  stateOverride?: UpdateUi
  className?: string
}

/**
 * Icon button of the top bar with the update mark at its top right. Generic on purpose: the plain "i", or any glyph of a merged help
 * button, carries the same mark and the same words. The 48 px target and the glyph never change size; the mark is laid over the corner.
 * Tooltip and aria-label name the state ("Info · Update verfügbar", "Info · Update wird installiert 42 %"); a non-administrator
 * always gets the plain icon.
 */
export default function InfoIcon({ children, label, to, onClick, current, tipSide = 'bottom', buttonProps, stateOverride, className = '' }: Props) {
  const { t } = useTranslation('dialogs')
  const ind = useUpdateIndicator(stateOverride)
  const text = ind.labelFor(label ?? t('updates.infoLabel'))
  const cls = `cl-icon-btn cl-topbtn cl-info-icon ${className}`.trim()
  const common = {
    className: cls,
    'aria-label': text,
    'aria-current': current ? ('page' as const) : undefined,
    'data-state': ind.state,
    'data-mark': ind.mark,
  }
  const inner = (
    <>
      {children ?? <Info size={20} aria-hidden />}
      <UpdateMark mark={ind.mark} progress={ind.progress} />
    </>
  )
  return (
    <Tip label={text} side={tipSide}>
      {to ? (
        <Link to={to} onClick={onClick} {...buttonProps} {...common}>{inner}</Link>
      ) : (
        <button type="button" onClick={onClick} {...buttonProps} {...common}>{inner}</button>
      )}
    </Tip>
  )
}
