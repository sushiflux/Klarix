import { useTranslation } from 'react-i18next'
import { CircleArrowDown, CircleCheck, CircleQuestionMark, CodeXml, LoaderCircle, Power, RefreshCw, ShieldCheck, TriangleAlert } from 'lucide-react'
import type { ComponentType } from 'react'
import type { UpdateStatus } from '../../api/updates'
import Tip from '../Layout/Tip'
import { updateTexts, type TextContext } from './updateTexts'
import type { UpdateIcon, UpdateUi } from './updateState'

const ICONS: Record<UpdateIcon, ComponentType<{ size?: number; className?: string; 'aria-hidden'?: boolean }>> = {
  question: CircleQuestionMark, code: CodeXml, refresh: RefreshCw, check: CircleCheck, 'arrow-down': CircleArrowDown, loader: LoaderCircle, power: Power, alert: TriangleAlert, 'shield-check': ShieldCheck,
}

interface Props {
  ui: UpdateUi
  status: UpdateStatus | null
  context?: TextContext
  onCheck: () => void
  onMain: () => void
}

/**
 * The card of the update slot, the same reserved height in every state: top row status icon, status line and main action; the detail
 * text (two lines reserved); bottom row progress bar with percent and "Nach Updates suchen" always at the same spot (the spinner covers
 * its invisible label). Only one button is filled. Purely presentational: the connected slot and the demo gallery both render it.
 */
export default function UpdateSlotCard({ ui, status, context, onCheck, onMain }: Props) {
  const { t, i18n } = useTranslation('dialogs')
  // i18n.language is read so the card re-renders with the language
  void i18n.language
  const text = updateTexts(ui, status, t, context)
  const Icon = ICONS[ui.icon]
  const busy = ui.check === 'busy'
  const disabled = ui.check === 'disabled'
  const showBar = ui.progress !== null || ui.indeterminate

  return (
    <section className="cl-update-slot" data-state={ui.state} data-tone={ui.tone} aria-label={t('updates.slot.label')}>
      <div className="cl-update-slot-top">
        <span className="cl-update-slot-ico" aria-hidden="true"><Icon size={22} className={ui.spin ? 'cl-spin' : undefined} aria-hidden /></span>
        <div className="cl-update-slot-txt">
          <div className="cl-update-slot-st" role="status">{text.status}</div>
          <div className="cl-update-slot-dt">{text.detail}</div>
        </div>
        <div className="cl-update-slot-main">
          {ui.main && (
            <button type="button" className={`cl-btn ${ui.filled === 'main' ? 'cl-btn-primary' : 'cl-btn-ghost'}`} onClick={onMain} data-act="main">
              {text.main}
            </button>
          )}
        </div>
      </div>
      <div className="cl-update-slot-bot">
        <div
          className={`cl-update-bar${ui.indeterminate ? ' cl-update-bar--ind' : ''}`}
          {...(showBar
            ? { role: 'progressbar', 'aria-label': t('updates.progress'), 'aria-valuemin': 0, 'aria-valuemax': 100, 'aria-valuenow': ui.indeterminate ? undefined : (ui.progress ?? 0) }
            : { 'aria-hidden': true })}
        >
          <i style={{ width: `${ui.indeterminate ? 30 : (ui.progress ?? 0)}%` }} />
        </div>
        <span className="cl-update-pct" data-off={ui.progress === null || undefined}>{ui.progress ?? 0} %</span>
        <Tip label={text.checkReason} side="top" block disabled={!disabled || !text.checkReason}>
          <button
            type="button"
            className={`cl-btn cl-loading-btn cl-update-check ${ui.filled === 'check' ? 'cl-btn-primary' : 'cl-btn-ghost'}`}
            data-act="check"
            data-loading={busy || undefined}
            aria-busy={busy || undefined}
            aria-disabled={disabled || undefined}
            onClick={() => { if (!disabled && !busy) onCheck() }}
          >
            <span className="cl-loading-btn-label">{t('updates.check')}</span>
            {busy && <span className="cl-loading-btn-spinner" aria-hidden />}
          </button>
        </Tip>
      </div>
    </section>
  )
}
