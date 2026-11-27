import { useId, useRef, type ComponentType } from 'react'
import { createPortal } from 'react-dom'
import { useTranslation } from 'react-i18next'
import { motion } from 'motion/react'
import { Bank, ChartPieSlice, PlugsConnected, Question, Sparkle, Tag, type IconProps } from '@phosphor-icons/react'
import CornerAction from '../controls/CornerAction'
import { useDialogBehavior } from '../../hooks/useDialogBehavior'
import { INTRO_STEPS, nextStep, previousStep, skip } from './helperStore'
import ManualLink from './ManualLink'

const ICONS: ComponentType<IconProps>[] = [Sparkle, Bank, PlugsConnected, Tag, ChartPieSlice, Question]

/**
 * The intro tour: a fixed-size dialog (nothing resizes between steps) that opens by itself once on the first start.
 * Skip, the X and Esc always work; the focus is trapped inside.
 */
export default function IntroTour({ index }: { index: number }) {
  const { t } = useTranslation('helper')
  const cardRef = useRef<HTMLDivElement>(null)
  const nextRef = useRef<HTMLButtonElement>(null)
  const titleId = useId()
  const bodyId = useId()
  const last = index === INTRO_STEPS - 1
  const Icon = ICONS[index] ?? Sparkle

  useDialogBehavior(cardRef, { onClose: skip, initialFocus: () => nextRef.current })

  return createPortal(
    <div className="cl-helper-overlay" data-helper>
      <motion.div
        ref={cardRef}
        className="cl-helper-intro cl-notched"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={bodyId}
        data-helper
        initial={{ opacity: 0, y: 12, scale: 0.98 }}
        animate={{ opacity: 1, y: 0, scale: 1 }}
        transition={{ type: 'spring', stiffness: 520, damping: 34 }}
        onKeyDown={(e) => {
          if (e.key === 'ArrowRight') nextStep()
          else if (e.key === 'ArrowLeft') previousStep()
        }}
      >
        <CornerAction kind="close" label={t('intro.skip')} onClick={skip} />
        <div className="cl-helper-intro-top">
          <span className="cl-helper-count">{t('intro.stepOf', { current: index + 1, total: INTRO_STEPS })}</span>
          <div className="cl-helper-progress" aria-hidden>
            {Array.from({ length: INTRO_STEPS }, (_, i) => (
              <span key={i} className="cl-helper-progress-seg" data-done={i <= index || undefined} />
            ))}
          </div>
        </div>
        <div className="cl-helper-intro-body" aria-live="polite">
          <div className="cl-helper-intro-icon" aria-hidden><Icon size={28} weight="regular" /></div>
          <h2 id={titleId} className="cl-helper-title cl-helper-title--intro">{t(`intro.s${index + 1}.title`)}</h2>
          <p id={bodyId} className="cl-helper-text">{t(`intro.s${index + 1}.body`)}</p>
          {last && <ManualLink screen={null} />}
        </div>
        <div className="cl-helper-footer">
          <button type="button" className="cl-btn cl-helper-skip" onClick={skip}>{t('intro.skip')}</button>
          <span className="cl-helper-spacer" />
          <button type="button" className="cl-btn cl-btn-ghost" onClick={previousStep} style={{ visibility: index === 0 ? 'hidden' : 'visible' }} disabled={index === 0} tabIndex={index === 0 ? -1 : 0}>
            {t('intro.back')}
          </button>
          <button ref={nextRef} type="button" className="cl-btn cl-btn-primary" onClick={nextStep}>
            {last ? t('intro.start') : t('intro.next')}
          </button>
        </div>
      </motion.div>
    </div>,
    document.body,
  )
}
