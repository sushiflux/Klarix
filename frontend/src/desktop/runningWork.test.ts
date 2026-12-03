import { beforeEach, describe, expect, it } from 'vitest'
import { getRunningWork, registerRunningWork, resetRunningWork } from './runningWork'

describe('runningWork registry', () => {
  beforeEach(resetRunningWork)

  it('is empty at first', () => {
    expect(getRunningWork()).toEqual([])
  })

  it('lists registered work in order and forgets it when released', () => {
    const a = registerRunningWork('Booking form')
    const b = registerRunningWork('Category form')
    expect(getRunningWork()).toEqual(['Booking form', 'Category form'])
    a()
    expect(getRunningWork()).toEqual(['Category form'])
    b()
    expect(getRunningWork()).toEqual([])
  })

  it('names the same label only once but keeps it until every holder released it', () => {
    const a = registerRunningWork('Form')
    const b = registerRunningWork('Form')
    expect(getRunningWork()).toEqual(['Form'])
    a()
    expect(getRunningWork()).toEqual(['Form'])
    b()
    expect(getRunningWork()).toEqual([])
  })

  it('releasing twice does no harm', () => {
    const a = registerRunningWork('Form')
    a()
    a()
    expect(getRunningWork()).toEqual([])
  })
})
