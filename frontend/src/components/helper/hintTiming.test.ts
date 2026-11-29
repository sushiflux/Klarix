import { describe, expect, it } from 'vitest'
import { decideHintStart, MAX_WAIT_LOADING_MS, MAX_WAIT_MS, QUIET_MS, type HintStartInput } from './hintTiming'

const base: HintStartInput = { found: 1, total: 4, loading: false, firstFoundAt: 1000, lastChangeAt: 1000, now: 1000 }

describe('decideHintStart', () => {
  it('stays idle while no control of the screen is on the page', () => {
    expect(decideHintStart({ ...base, found: 0, firstFoundAt: null })).toEqual({ action: 'idle' })
  })

  it('starts at once when every control is there', () => {
    expect(decideHintStart({ ...base, found: 4 })).toEqual({ action: 'start' })
  })

  it('waits for the page to settle when only some controls are there, then starts (empty list page)', () => {
    expect(decideHintStart(base)).toEqual({ action: 'wait', ms: QUIET_MS })
    expect(decideHintStart({ ...base, now: 1000 + QUIET_MS })).toEqual({ action: 'start' })
  })

  it('a new DOM change restarts the quiet period', () => {
    const d = decideHintStart({ ...base, lastChangeAt: 1100, now: 1150 })
    expect(d).toEqual({ action: 'wait', ms: QUIET_MS - 50 })
  })

  it('starts after the upper bound even when the page keeps changing', () => {
    expect(decideHintStart({ ...base, lastChangeAt: 1000 + MAX_WAIT_MS - 1, now: 1000 + MAX_WAIT_MS })).toEqual({ action: 'start' })
  })

  it('does not start on quiet alone while something is loading, but on the longer bound', () => {
    expect(decideHintStart({ ...base, loading: true, found: 2, now: 1500 })).toEqual({ action: 'wait', ms: MAX_WAIT_LOADING_MS - 500 })
    expect(decideHintStart({ ...base, loading: true, found: 4 })).toEqual({ action: 'start' })
    expect(decideHintStart({ ...base, loading: true, now: 1000 + MAX_WAIT_LOADING_MS })).toEqual({ action: 'start' })
  })
})
