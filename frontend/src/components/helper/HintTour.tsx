import { useCallback, useEffect, useId, useLayoutEffect, useRef } from 'react'
import { createPortal } from 'react-dom'
import { useTranslation } from 'react-i18next'
import { findHintTarget, finish, nextStep, previousStep, skip, type HelperSession } from './helperStore'
import { layoutRect, layoutViewport } from '../../lib/layoutPx'
import { useDialogBehavior } from '../../hooks/useDialogBehavior'
import ManualLink from './ManualLink'

type HintSession = Extract<HelperSession, { kind: 'hints' }>

const SPOT_PAD = 6   // room between the control and the edge of the spotlight
const GAP = 14       // room between the spotlight and the card
const MARGIN = 12    // the card never gets closer than this to the window edge

/**
 * Hints of one screen: the page dims, a spotlight sits on the real control (found by data-hint) and a small card beside it says what
 * the control does. Geometry is written straight to the elements (no React state), so following scroll, resize and layout changes
 * costs nothing and nothing else on the page moves. The card stays inside the window; a control that vanished is skipped.
 */
export default function HintTour({ session }: { session: HintSession }) {
  const { t } = useTranslation()
  const step = session.steps[session.index]
  const total = session.steps.length
  const last = session.index === total - 1
  const spotRef = useRef<HTMLDivElement>(null)
  const cardRef = useRef<HTMLDivElement>(null)
  const nextRef = useRef<HTMLButtonElement>(null)
  const titleId = useId()
  const bodyId = useId()
  const placed = useRef(false)

  useDialogBehavior(cardRef, { onClose: skip, initialFocus: () => nextRef.current })

  const place = useCallback(() => {
    const spot = spotRef.current
    const card = cardRef.current
    if (!spot || !card) return
    const el = findHintTarget(step.target)
    if (!el) {
      // The control left the page while the tour runs: skip it instead of pointing at nothing
      if (session.index + 1 >= total) finish()
      else nextStep()
      return
    }
    const { width: vw, height: vh } = layoutViewport()
    const r = layoutRect(el)
    const left = Math.max(r.left - SPOT_PAD, 4)
    const top = Math.max(r.top - SPOT_PAD, 4)
    const right = Math.min(r.right + SPOT_PAD, vw - 4)
    const bottom = Math.min(r.bottom + SPOT_PAD, vh - 4)
    spot.style.transform = `translate(${left}px, ${top}px)`
    spot.style.width = `${Math.max(right - left, 0)}px`
    spot.style.height = `${Math.max(bottom - top, 0)}px`

    const cw = card.offsetWidth
    const ch = card.offsetHeight
    const room = { bottom: vh - bottom, top, right: vw - right, left }
    const fits = (side: 'bottom' | 'top' | 'right' | 'left') =>
      side === 'bottom' || side === 'top' ? room[side] >= ch + GAP + MARGIN : room[side] >= cw + GAP + MARGIN
    const order: Array<'bottom' | 'top' | 'right' | 'left'> = ['bottom', 'top', 'right', 'left']
    const side = order.find(fits) ?? order.reduce((a, b) => (room[b] > room[a] ? b : a))
    let x: number
    let y: number
    if (side === 'bottom') { x = left + (right - left) / 2 - cw / 2; y = bottom + GAP }
    else if (side === 'top') { x = left + (right - left) / 2 - cw / 2; y = top - GAP - ch }
    else if (side === 'right') { x = right + GAP; y = top + (bottom - top) / 2 - ch / 2 }
    else { x = left - GAP - cw; y = top + (bottom - top) / 2 - ch / 2 }
    x = Math.min(Math.max(x, MARGIN), Math.max(vw - cw - MARGIN, MARGIN))
    y = Math.min(Math.max(y, MARGIN), Math.max(vh - ch - MARGIN, MARGIN))
    card.style.transform = `translate(${Math.round(x)}px, ${Math.round(y)}px)`
    card.dataset.side = side
    if (!placed.current) {
      placed.current = true
      spot.dataset.ready = 'true'
      card.dataset.ready = 'true'
    }
  }, [step.target, session.index, total])

  // New step: bring the control into view (only when it is not comfortably visible), then place
  useLayoutEffect(() => {
    const el = findHintTarget(step.target)
    if (el) {
      const r = layoutRect(el)
      if (r.top < 8 || r.bottom > layoutViewport().height - 8) el.scrollIntoView({ block: 'center', inline: 'nearest' })
    }
    place()
  }, [step.target, place])

  // Follow scrolling (any scroll container), resizing and late layout changes
  useEffect(() => {
    let frame = 0
    const schedule = () => {
      if (frame) return
      frame = requestAnimationFrame(() => {
        frame = 0
        place()
      })
    }
    window.addEventListener('resize', schedule)
    window.addEventListener('scroll', schedule, true)
    const poll = window.setInterval(schedule, 250)
    const el = findHintTarget(step.target)
    const observer = el && typeof ResizeObserver !== 'undefined' ? new ResizeObserver(schedule) : null
    if (el && observer) observer.observe(el)
    return () => {
      window.removeEventListener('resize', schedule)
      window.removeEventListener('scroll', schedule, true)
      window.clearInterval(poll)
      observer?.disconnect()
      if (frame) cancelAnimationFrame(frame)
    }
  }, [place, step.target])

  return createPortal(
    <div className="cl-helper-hints" data-helper>
      {/* The click catcher keeps the page behind the tour from being operated; the dimming comes from the spotlight's shadow */}
      <div className="cl-helper-catch" aria-hidden />
      <div ref={spotRef} className="cl-helper-spot" aria-hidden />
      <div
        ref={cardRef}
        className="cl-helper-card"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={bodyId}
        data-helper
        onKeyDown={(e) => {
          if (e.key === 'ArrowRight') nextStep()
          else if (e.key === 'ArrowLeft') previousStep()
        }}
      >
        <div aria-live="polite">
          <div className="cl-helper-count">{t('helper:hints.stepOf', { current: session.index + 1, total })}</div>
          <h2 id={titleId} className="cl-helper-title">{t(step.titleKey)}</h2>
          <p id={bodyId} className="cl-helper-text">{t(step.bodyKey)}</p>
        </div>
        {/* The last step points to the manual chapter of this screen (the empty-screen card has no chapter of its own) */}
        {last && step.id !== '__empty' && <ManualLink screen={session.screen} />}
        <div className="cl-helper-footer cl-helper-footer--card">
          <button type="button" className="cl-btn cl-helper-skip" onClick={skip}>{t('helper:hints.skip')}</button>
          <span className="cl-helper-spacer" />
          {session.index > 0 && (
            <button type="button" className="cl-btn cl-btn-ghost" onClick={previousStep}>{t('helper:hints.back')}</button>
          )}
          <button ref={nextRef} type="button" className="cl-btn cl-btn-primary" onClick={nextStep}>
            {last ? t('helper:hints.finish') : t('helper:hints.next')}
          </button>
        </div>
      </div>
    </div>,
    document.body,
  )
}
