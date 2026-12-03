import { describe, expect, it } from 'vitest'
import type { UpdateStatus } from '../../api/updates'
import deFrame from '../../i18n/locales/de/frame.json'
import enFrame from '../../i18n/locales/en/frame.json'
import { channelFromTag, desktopUnsupported, installFact } from './updateFacts'

const status = (over: Partial<UpdateStatus> = {}): UpdateStatus => ({
  status: 'up_to_date', currentVersion: '2031.4.1', currentDisplay: '2031.4.1', currentChannel: 'nightly', updateAvailable: false,
  platform: 'docker', install: { mode: 'one_click' }, ...over,
})

describe('installFact: server edition stays as it was', () => {
  it('maps every install mode', () => {
    expect(installFact(status({ install: { mode: 'one_click', updater: { present: true, protocolOk: true, ready: true, version: '1.2.3' } } }), false)).toBe('oneClick')
    expect(installFact(status({ install: { mode: 'one_click' } }), false)).toBe('oneClickPlain')
    expect(installFact(status({ install: { mode: 'manual' } }), false)).toBe('manual')
    expect(installFact(status({ install: { mode: 'manual', updater: { present: true, protocolOk: true, ready: false } } }), false)).toBe('manualNotReady')
    expect(installFact(status({ install: { mode: 'manual', updater: { present: true, protocolOk: true, ready: false, problem: 'access_denied' } } }), false)).toBe('manualAccessDenied')
    expect(installFact(status({ platform: 'unraid', install: { mode: 'platform' } }), false)).toBe('unraid')
    expect(installFact(status({ install: { mode: 'none' } }), false)).toBe('none')
    expect(installFact(null, false)).toBe('none')
  })
  it('a disabled "not-installed" status is no program wording in a browser', () => {
    expect(installFact(status({ status: 'disabled', disabledReason: 'not-installed', install: { mode: 'none' } }), false)).toBe('none')
  })
})

describe('installFact: the Windows program', () => {
  it('a copy the setup did not install, whichever way the backend says it', () => {
    expect(installFact(status({ platform: 'windows-desktop', status: 'disabled', disabledReason: 'not-installed', install: { mode: 'none' } }), true)).toBe('desktopNotInstalled')
    expect(installFact(status({ install: { mode: 'none' } }), true)).toBe('desktopNotInstalled')
    expect(installFact(status({ install: { mode: 'desktop' }, desktop: { state: 'unsupported', unsupportedReason: 'not-installed' } }), true)).toBe('desktopNotInstalled')
    expect(installFact(status({ status: 'disabled', disabledReason: 'not-installed', install: { mode: 'desktop' } }), true)).toBe('desktopNotInstalled')
  })
  it('a development build', () => {
    expect(installFact(status({ install: { mode: 'desktop' }, desktop: { state: 'unsupported', unsupportedReason: 'dev' } }), true)).toBe('desktopDev')
    expect(installFact(status({ status: 'disabled', disabledReason: 'dev', install: { mode: 'none' } }), true)).toBe('desktopDev')
  })
  it('an installed program, and every state before or beside it, uses the program sentence', () => {
    expect(installFact(status({ platform: 'windows-desktop', install: { mode: 'desktop' } }), true)).toBe('desktop')
    expect(installFact(status({ install: { mode: 'desktop' }, desktop: { state: 'downloading' } }), true)).toBe('desktop')
    expect(installFact(null, true)).toBe('desktop')
  })
  it('never yields a server-edition fact, whatever the platform field says', () => {
    for (const platform of ['docker', 'unraid', 'other', 'windows-desktop'] as const) {
      for (const mode of ['one_click', 'manual', 'platform', 'desktop', 'none'] as const) {
        expect(['desktop', 'desktopNotInstalled', 'desktopDev']).toContain(installFact(status({ platform, install: { mode } }), true))
      }
    }
  })
})

describe('channelFromTag', () => {
  it('server edition: the image tag decides', () => {
    expect(channelFromTag(status({ imageTag: 'nightly' }), false)).toBe('nightly')
    expect(channelFromTag(status(), false)).toBeNull()
  })
  it('program: never a tag, the channel comes from the installation', () => {
    expect(channelFromTag(status({ imageTag: 'nightly' }), true)).toBeNull()
    expect(channelFromTag(null, true)).toBeNull()
  })
})

describe('desktopUnsupported', () => {
  it('is null for a working program', () => {
    expect(desktopUnsupported(status({ install: { mode: 'desktop' } }))).toBeNull()
  })
})

describe('program wording', () => {
  const forbidden = /image|tag\b|docker|container|server|unraid/i
  const keys = ['desktop', 'desktopNotInstalled', 'desktopDev'] as const
  it.each([['de', deFrame], ['en', enFrame]] as const)('%s: program texts of the card have no server wording', (_l, frame) => {
    for (const k of keys) expect(frame.admin.installMode[k]).not.toMatch(forbidden)
    expect(frame.admin.updateChannelByInstall).not.toMatch(forbidden)
  })
})
