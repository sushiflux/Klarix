import { describe, expect, it } from 'vitest'
import { scheduleReady, type ReadyEnvironment } from './readySignal'

/** A page whose frames and timers are driven by hand: `frames` only run when the test says so (never, for a hidden page). */
function fakePage(visible: boolean) {
  const frames = new Map<number, () => void>()
  const timers = new Map<number, () => void>()
  const listeners = new Set<() => void>()
  let next = 1
  const state = { visible }
  const env: ReadyEnvironment = {
    requestFrame: (callback) => { const id = next++; frames.set(id, callback); return id },
    cancelFrame: (id) => { frames.delete(id) },
    setTimer: (callback) => { const id = next++; timers.set(id, callback); return id },
    clearTimer: (id) => { timers.delete(id) },
    isVisible: () => state.visible,
    onVisibilityChange: (listener) => { listeners.add(listener); return () => { listeners.delete(listener) } },
  }
  /** Runs the frames that are waiting right now (a frame that asks for the next one lands in the following round). */
  const runFrames = () => { const due = [...frames.entries()]; frames.clear(); for (const [, callback] of due) callback() }
  const runTimers = () => { const due = [...timers.entries()]; timers.clear(); for (const [, callback] of due) callback() }
  const setVisible = (value: boolean) => { state.visible = value; for (const listener of [...listeners]) listener() }
  return { env, frames, timers, listeners, runFrames, runTimers, setVisible }
}

describe('scheduleReady', () => {
  it('a hidden page never gets a frame, and the message still goes out once, in a macrotask', () => {
    const page = fakePage(false)
    let sent = 0
    scheduleReady(() => { sent++ }, page.env)

    expect(sent, 'not synchronously: the commit has to finish first').toBe(0)
    expect(page.frames.size, 'no frame is waited for in a hidden page').toBe(0)
    page.runFrames()
    expect(sent, 'frames never fire in a hidden page').toBe(0)

    page.runTimers()
    expect(sent).toBe(1)
    page.runTimers()
    page.runFrames()
    expect(sent, 'exactly once').toBe(1)
    expect(page.listeners.size, 'nothing keeps listening afterwards').toBe(0)
  })

  it('a visible page is told after two frames, not before', () => {
    const page = fakePage(true)
    let sent = 0
    scheduleReady(() => { sent++ }, page.env)

    expect(sent).toBe(0)
    page.runFrames()
    expect(sent, 'after the first frame the paint is not done yet').toBe(0)
    page.runFrames()
    expect(sent).toBe(1)
    page.runFrames()
    page.runTimers()
    expect(sent, 'exactly once').toBe(1)
    expect(page.listeners.size).toBe(0)
  })

  it('a page that turns hidden while it waits for its frames falls back to the macrotask', () => {
    const page = fakePage(true)
    let sent = 0
    scheduleReady(() => { sent++ }, page.env)

    page.runFrames()
    page.setVisible(false)
    expect(page.frames.size, 'the pending frame is given up').toBe(0)
    expect(sent).toBe(0)
    page.runTimers()
    expect(sent).toBe(1)
    page.setVisible(true)
    page.runFrames()
    page.runTimers()
    expect(sent, 'exactly once').toBe(1)
  })

  it('a page that turns visible later does not send a second time', () => {
    const page = fakePage(false)
    let sent = 0
    scheduleReady(() => { sent++ }, page.env)
    page.runTimers()
    page.setVisible(true)
    page.runFrames()
    page.runFrames()
    expect(sent).toBe(1)
  })

  it('cancelling stops everything: frames, timer and listener, and nothing is sent', () => {
    for (const visible of [true, false]) {
      const page = fakePage(visible)
      let sent = 0
      const cancel = scheduleReady(() => { sent++ }, page.env)
      cancel()

      expect(page.frames.size).toBe(0)
      expect(page.timers.size).toBe(0)
      expect(page.listeners.size).toBe(0)
      page.runFrames()
      page.runTimers()
      page.setVisible(!visible)
      page.runTimers()
      expect(sent, `visible=${visible}`).toBe(0)
    }
  })

  it('cancelling between the two frames sends nothing', () => {
    const page = fakePage(true)
    let sent = 0
    const cancel = scheduleReady(() => { sent++ }, page.env)
    page.runFrames()
    cancel()
    page.runFrames()
    expect(sent).toBe(0)
    expect(page.frames.size).toBe(0)
  })

  it('cancelling after the message was sent is harmless', () => {
    const page = fakePage(false)
    let sent = 0
    const cancel = scheduleReady(() => { sent++ }, page.env)
    page.runTimers()
    cancel()
    expect(sent).toBe(1)
  })
})
