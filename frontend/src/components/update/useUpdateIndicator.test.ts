import { createElement } from 'react'
import { renderToString } from 'react-dom/server'
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import type { UpdateRun, UpdateStatus } from '../../api/updates'
import i18n from '../../i18n'
import { mapUpdateState, type UpdateUi } from './updateState'
import { useUpdateIndicator, type UpdateIndicator } from './useUpdateIndicator'

// The hook has no DOM need: it is rendered once on the server (no provider, so the live state is the plain icon of a non-administrator)
// with `override` standing in for the real state, as the demo gallery does.

let before: string
beforeAll(async () => { before = i18n.language })
afterAll(async () => { await i18n.changeLanguage(before) })

const status = (over: Partial<UpdateStatus> = {}): UpdateStatus => ({
  status: 'update_available', currentVersion: '2031.4.1', currentDisplay: '2031.4.1', currentChannel: 'release', updateAvailable: true,
  latest: { tag: 'v2031.4.2', version: '2031.4.2', display: '2031.4.2', channel: 'release' }, platform: 'docker', install: { mode: 'one_click' }, ...over,
})
const run = (state: UpdateRun['state'], over: Partial<UpdateRun> = {}): UpdateRun => ({ runId: 'r', state, fromVersion: '2031.4.1', targetVersion: '2031.4.2', ...over })
const ui = (over: Partial<Parameters<typeof mapUpdateState>[0]> = {}) =>
  mapUpdateState({ admin: true, status: status(), run: null, checking: false, requestError: null, connectionLost: false, ...over })

async function indicator(lang: 'de' | 'en', override?: UpdateUi): Promise<UpdateIndicator> {
  await i18n.changeLanguage(lang)
  let out!: UpdateIndicator
  function Probe() { out = useUpdateIndicator(override); return null }
  renderToString(createElement(Probe))
  return out
}

describe('useUpdateIndicator', () => {
  it('without a provider (and without override) it is the plain icon', async () => {
    const x = await indicator('de')
    expect(x).toMatchObject({ state: 'hidden', mark: 'plain', progress: null, active: false, tooltip: 'Info', hint: '' })
    expect(x.labelFor('Hilfe')).toBe('Hilfe')
  })

  it('available: hint and labelFor in German', async () => {
    const x = await indicator('de', ui())
    expect(x).toMatchObject({ state: 'available', mark: 'dot', active: true, progress: null, tooltip: 'Info · Update verfügbar', hint: 'Update verfügbar' })
    expect(x.labelFor('Hilfe')).toBe('Hilfe · Update verfügbar')
    expect(x.labelFor('Menü öffnen')).toBe('Menü öffnen · Update verfügbar')
  })

  it('available: hint and labelFor in English', async () => {
    const x = await indicator('en', ui())
    expect(x.tooltip).toBe('Info · Update available')
    expect(x.hint).toBe('Update available')
    expect(x.labelFor('Open menu')).toBe('Open menu · Update available')
  })

  it('installing: the percentage is in tooltip and hint, the ring is an active mark', async () => {
    const x = await indicator('de', ui({ run: run('running', { progress: 42 }) }))
    expect(x).toMatchObject({ state: 'installing', mark: 'ring-dot', progress: 42, active: true, tooltip: 'Info · Update wird installiert 42 %', hint: 'Update wird installiert 42 %' })
    expect(x.labelFor('Hilfe')).toBe('Hilfe · Update wird installiert 42 %')
  })

  it('check failed: the triangle is active and named in the label', async () => {
    const x = await indicator('de', ui({ requestError: { code: 'update.x', message: 'Fehler.' } }))
    expect(x).toMatchObject({ state: 'check-failed', mark: 'warn', active: true, hint: 'Update-Suche fehlgeschlagen' })
    expect(x.labelFor('Hilfe')).toBe('Hilfe · Update-Suche fehlgeschlagen')
  })

  it('plain states (up to date, dev, succeeded, checking) are not active and do not change the label', async () => {
    const plains = [
      ui({ status: status({ status: 'up_to_date', updateAvailable: false, latest: undefined }) }),
      ui({ status: status({ status: 'disabled', disabledReason: 'dev', updateAvailable: false, latest: undefined }) }),
      ui({ checking: true }),
      ui({ status: status({ status: 'up_to_date', updateAvailable: false, currentVersion: '2031.4.2' }), run: run('succeeded') }),
    ]
    for (const lang of ['de', 'en'] as const) for (const p of plains) {
      const x = await indicator(lang, p)
      expect(x).toMatchObject({ mark: 'plain', active: false, tooltip: 'Info', hint: '' })
      expect(x.labelFor('Hilfe')).toBe('Hilfe')
    }
  })

  it('a non-administrator never gets a hint, even with an offer on the server', async () => {
    const x = await indicator('de', ui({ admin: false }))
    expect(x).toMatchObject({ state: 'hidden', active: false, hint: '' })
  })

  it('the texts follow the language', async () => {
    const o = ui({ run: run('running', { appOffline: true }) })
    expect((await indicator('de', o)).tooltip).toBe('Info · Klarix startet neu')
    expect((await indicator('en', o)).tooltip).toBe('Info · Klarix is restarting')
  })
})
