import { useEffect } from 'react'
import IntroTour from './IntroTour'
import HintTour from './HintTour'
import { useOtherOverlayOpen } from './overlayWatch'
import { availableSteps, cancel, isScreenSeen, startHints, startIntro, useHelperState } from './helperStore'

const INTRO_DELAY_MS = 800        // a moment after the layout appeared, so a "What's new" window can claim the screen first
const HINTS_POLL_MS = 250         // controls often appear only after their data arrived
const HINTS_POLL_TRIES = 16       // about four seconds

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
    let tries = 0
    const id = window.setInterval(() => {
      tries += 1
      const found = availableSteps(screen).length
      // Start once the controls are there (at least two, or all when the screen has fewer); give up quietly after a few seconds.
      // A screen that never showed a single control is not marked as seen, so it gets its turn on the next visit.
      if (found >= Math.min(2, screen.steps.length) || tries >= HINTS_POLL_TRIES) {
        window.clearInterval(id)
        if (found > 0) startHints({ manual: false })
      }
    }, HINTS_POLL_MS)
    return () => window.clearInterval(id)
  }, [session, blocked, introSeen, screen, seenVersion])

  // A tour that belongs to another screen than the one on display (history navigation underneath it) ends without a trace
  useEffect(() => {
    if (session?.kind === 'hints' && session.screen !== screen?.screen) cancel()
  }, [session, screen])

  if (blocked || !session) return null
  return session.kind === 'intro' ? <IntroTour index={session.index} /> : <HintTour key={session.screen} session={session} />
}
