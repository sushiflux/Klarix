import { describe, expect, it } from 'vitest'
import { toDesktopInfo } from './desktop'

const dto = (updates: { supported: boolean; unsupportedReason?: 'dev' | 'not-installed' | null }) => ({
  program: {
    dataFolder: 'C:/Example/data', logFolder: 'C:/Example/data/logs', installationChannel: 'nightly',
    autostart: { enabled: false, blockedByWindows: false }, updates,
  },
})

describe('toDesktopInfo', () => {
  it('maps the paths and the autostart state of GET /api/desktop', () => {
    const info = toDesktopInfo(dto({ supported: true }))
    expect(info.dataFolder).toBe('C:/Example/data')
    expect(info.logFolder).toBe('C:/Example/data/logs')
    expect(info.autostart).toEqual({ enabled: false, blockedByWindows: false, unsupportedReason: null })
  })

  it('a copy that cannot update itself cannot start with Windows, with the same reason', () => {
    expect(toDesktopInfo(dto({ supported: false, unsupportedReason: 'dev' })).autostart.unsupportedReason).toBe('dev')
    expect(toDesktopInfo(dto({ supported: false, unsupportedReason: 'not-installed' })).autostart.unsupportedReason).toBe('not-installed')
    expect(toDesktopInfo(dto({ supported: false })).autostart.unsupportedReason).toBe('not-installed')
  })
})
