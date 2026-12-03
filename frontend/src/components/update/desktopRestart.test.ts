import { describe, expect, it } from 'vitest'
import { confirmsRunningWork, isRunningWorkRefusal, restartNeedsDialog, RESTART_DIALOG, serverWorkOnRestart } from './desktopRestart'

describe('restart flow decisions', () => {
  it('restarts at once when no unsaved input is registered', () => {
    expect(restartNeedsDialog([])).toBe(false)
  })

  it('asks first when something unsaved is registered', () => {
    expect(restartNeedsDialog(['Booking form'])).toBe(true)
  })

  it('treats the 409 of the server as a reason to ask only before the request confirmed', () => {
    expect(isRunningWorkRefusal({ code: 'update.desktop.running_work' }, false)).toBe(true)
    expect(isRunningWorkRefusal({ code: 'update.desktop.running_work' }, true)).toBe(false)
    expect(isRunningWorkRefusal({ code: 'update.desktop.backup_failed' }, false)).toBe(false)
  })

  it('keeps the dialog name of the contract', () => {
    expect(RESTART_DIALOG).toBe('update-restart')
  })
})

describe('confirming running server work', () => {
  it('the first click only asks: nothing is confirmed while the server list was never shown', () => {
    expect(confirmsRunningWork(null)).toBe(false)
  })

  it('after the 409 list was shown the second click confirms it', () => {
    expect(confirmsRunningWork('Bank sync waits for a TAN')).toBe(true)
  })

  it('the server then answers 409 only to the unconfirmed ask', () => {
    expect(isRunningWorkRefusal({ code: 'update.desktop.running_work' }, confirmsRunningWork(null))).toBe(true)
    expect(isRunningWorkRefusal({ code: 'update.desktop.running_work' }, confirmsRunningWork('x'))).toBe(false)
  })

  it('a fresh ask discards an old list, a confirming restart keeps what was shown', () => {
    expect(serverWorkOnRestart('old list', false)).toBeNull()
    expect(serverWorkOnRestart('shown list', true)).toBe('shown list')
    expect(serverWorkOnRestart(null, false)).toBeNull()
  })
})
