// When the page tells the program window "the final UI is up" (`shell.ready`). The window swaps its loading view for the page on this message.
//
// The wanted moment is "after the first paint of the final UI": two animation frames after React committed it. But a page that is not
// visible (the window starts minimised, or the host keeps the web view hidden until this message) never runs animation frames, so waiting for
// them would wait forever. In that case the message goes out in a macrotask right after the commit instead: nothing is painted yet anyway, and
// the window has the page's final DOM when it shows it.

/** What the scheduler needs from the page; the real ones by default, fakes in the tests. */
export interface ReadyEnvironment {
  requestFrame: (callback: () => void) => number
  cancelFrame: (handle: number) => void
  setTimer: (callback: () => void, ms: number) => number
  clearTimer: (handle: number) => void
  isVisible: () => boolean
  onVisibilityChange: (listener: () => void) => () => void
}

export const browserReadyEnvironment: ReadyEnvironment = {
  requestFrame: (callback) => requestAnimationFrame(callback),
  cancelFrame: (handle) => cancelAnimationFrame(handle),
  setTimer: (callback, ms) => window.setTimeout(callback, ms),
  clearTimer: (handle) => window.clearTimeout(handle),
  isVisible: () => document.visibilityState === 'visible',
  onVisibilityChange: (listener) => {
    document.addEventListener('visibilitychange', listener)
    return () => document.removeEventListener('visibilitychange', listener)
  },
}

/**
 * Calls `send` exactly once, as late as the page allows: a visible page after two animation frames, a hidden page in the next macrotask.
 * A page that turns hidden while it waits for the frames falls back to the macrotask. Returns the cancel function (nothing is sent after it).
 */
export function scheduleReady(send: () => void, env: ReadyEnvironment = browserReadyEnvironment): () => void {
  let done = false
  let cancelled = false
  let firstFrame: number | undefined
  let secondFrame: number | undefined
  let timer: number | undefined

  const fire = () => {
    if (done || cancelled) return
    done = true
    stop()
    send()
  }
  const stopFrames = () => {
    if (firstFrame !== undefined) env.cancelFrame(firstFrame)
    if (secondFrame !== undefined) env.cancelFrame(secondFrame)
    firstFrame = secondFrame = undefined
  }
  const stopTimer = () => {
    if (timer !== undefined) env.clearTimer(timer)
    timer = undefined
  }
  const fireLater = () => {
    stopFrames()
    if (timer === undefined) timer = env.setTimer(fire, 0)
  }

  const stopWatching = env.onVisibilityChange(() => {
    if (!done && !env.isVisible()) fireLater()
  })
  function stop() {
    stopFrames()
    stopTimer()
    stopWatching()
  }

  if (env.isVisible()) {
    firstFrame = env.requestFrame(() => {
      firstFrame = undefined
      secondFrame = env.requestFrame(() => {
        secondFrame = undefined
        fire()
      })
    })
  } else {
    fireLater()
  }

  return () => {
    cancelled = true
    stop()
  }
}
