import { useHelperState, startHints, startIntro, restartAll } from './helperStore'

/**
 * Entry points of the live helper for buttons: the "?" in the top bar and the restart button in "Mein Konto".
 * `show()` runs the hints of the current page; on a page without hints it shows the intro instead (never nothing).
 */
export function useHelper() {
  const { screen, session } = useHelperState()
  return {
    screen: screen?.screen ?? null,
    running: session !== null,
    show: () => {
      if (!startHints({ manual: true })) startIntro()
    },
    restartAll,
  }
}
