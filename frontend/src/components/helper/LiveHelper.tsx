import { useEffect } from 'react'
import IntroTour from './IntroTour'
import HintTour from './HintTour'
import { useOtherOverlayOpen } from './overlayWatch'
import { decideHintStart } from './hintTiming'
import { availableSteps, cancel, isScreenSeen, startHints, startIntro, useHelperState } from './helperStore'

const INTRO_DELAY_MS = 800        // a moment after the layout appeared, so a "What's new" window can claim the screen first

/**
 * The live helper. Mount once inside the signed-in layout. It opens the intro once on the first start, then each screen's hints once
 * on its first visit (the "?" button brings them back), and it waits while a dialog or another overlay owns the screen.
 */
export default function LiveHelper() {
  const { session, screen, introSeen, seenVersion } = useHelperState()
  const blocked = useOtherOverlayOpen()

  // Automatic starts: intro first, then the hints of the screen on display, each only while not seen yet
  useEffect(() => {
    if (session || blocked) return
    if (!introSeen) {
      const id = window.setTimeout(startIntro, INTRO_DELAY_MS)
      return () => window.clearTimeout(id)
    }
    if (!screen || isScreenSeen(screen.screen)) return
    // Start as soon as the screen's marked controls are rendered: a MutationObserver re-checks on every DOM change (no polling, no
    // fixed wait). A screen with no control on the page yet stays unmarked and gets its turn once one appears; leaving the screen
    // before that cancels everything without marking it as seen.
    let timer = 0
    let frame = 0
    let firstFoundAt: number | null = null
    let lastChangeAt = performance.now()
    const check = () => {
      window.clearTimeout(timer)
      const found = availableSteps(screen).length
      const now = performance.now()
      if (found > 0 && firstFoundAt === null) firstFoundAt = now
      const loading = document.querySelector('.cl-spinner') !== null
      const d = decideHintStart({ found, total: screen.steps.length, loading, firstFoundAt, lastChangeAt, now })
      if (d.action === 'start') {
        observer.disconnect()
        startHints({ manual: false })
      } else if (d.action === 'wait') timer = window.setTimeout(check, d.ms)
    }
    const observer = new MutationObserver(() => {
      lastChangeAt = performance.now()
      if (frame) return
      frame = requestAnimationFrame(() => {
        frame = 0
        check()
      })
    })
    observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['hidden', 'inert', 'class', 'style'] })
    check()
    return () => {
      observer.disconnect()
      window.clearTimeout(timer)
      if (frame) cancelAnimationFrame(frame)
    }
  }, [session, blocked, introSeen, screen, seenVersion])

  // A tour that belongs to another screen than the one on display (history navigation underneath it) ends without a trace
  useEffect(() => {
    if (session?.kind === 'hints' && session.screen !== screen?.screen) cancel()
  }, [session, screen])

  if (blocked || !session) return null
  return session.kind === 'intro' ? <IntroTour index={session.index} /> : <HintTour key={session.screen} session={session} />
}
