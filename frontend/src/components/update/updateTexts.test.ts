import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import type { UpdateRun, UpdateRunState, UpdateStatus } from '../../api/updates'
import i18n from '../../i18n'
import { mapUpdateState, type UpdateInputs, type UpdateUi } from './updateState'
import { formatWhen, tooltipText, updateTexts } from './updateTexts'

// Texts of the info icon and the slot, exactly as in the rule ("Notice: the info icon") and plan section 3. Invented data only.

const de = i18n.getFixedT('de', 'dialogs')
const en = i18n.getFixedT('en', 'dialogs')
const langs = [['de', de], ['en', en]] as const

let before: string
beforeAll(async () => { before = i18n.language; await i18n.changeLanguage('de') })
afterAll(async () => { await i18n.changeLanguage(before) })

const status = (over: Partial<UpdateStatus> = {}): UpdateStatus => ({
  status: 'up_to_date', currentVersion: '2031.4.1', currentDisplay: '2031.4.1', currentChannel: 'release', checkChannel: 'release', updateAvailable: false,
  platform: 'docker', install: { mode: 'one_click' }, ...over,
})
const offer = (over: Partial<UpdateStatus> = {}): UpdateStatus =>
  status({ status: 'update_available', updateAvailable: true, latest: { tag: 'v2031.4.2', version: '2031.4.2', display: '2031.4.2', channel: 'release' }, ...over })
const run = (state: UpdateRunState, over: Partial<UpdateRun> = {}): UpdateRun => ({ runId: 'run-aaa', state, fromVersion: '2031.4.1', targetVersion: '2031.4.2', ...over })
const map = (over: Partial<UpdateInputs> = {}) => mapUpdateState({ admin: true, status: status(), run: null, checking: false, requestError: null, connectionLost: false, ...over })
const err = { code: 'update.check_failed', message: 'Die Suche ist fehlgeschlagen. Zweiter Satz.' }

describe('tooltip and aria-label (rule: never colour alone)', () => {
  const tip = (ui: UpdateUi, t: typeof de) => tooltipText(ui, t)

  it('German texts exactly as in the rule and plan', () => {
    expect(tip(map(), de)).toBe('Info')
    expect(tip(map({ status: offer() }), de)).toBe('Info · Update verfügbar')
    expect(tip(map({ run: run('running', { progress: 42 }) }), de)).toBe('Info · Update wird installiert 42 %')
    expect(tip(map({ run: run('running', { appOffline: true }) }), de)).toBe('Info · Klarix startet neu')
    expect(tip(map({ requestError: err }), de)).toBe('Info · Update-Suche fehlgeschlagen')
    expect(tip(map({ run: run('failed') }), de)).toBe('Info · Update fehlgeschlagen')
    expect(tip(map({ run: run('rolled_back') }), de)).toBe('Info · Update fehlgeschlagen, alte Version wiederhergestellt')
    expect(tip(map({ run: run('rollback_failed') }), de)).toBe('Info · Update fehlgeschlagen, Eingriff nötig')
  })

  it('English texts exactly as in the plan', () => {
    expect(tip(map(), en)).toBe('Info')
    expect(tip(map({ status: offer() }), en)).toBe('Info · Update available')
    expect(tip(map({ run: run('running', { progress: 42 }) }), en)).toBe('Info · Installing update 42 %')
    expect(tip(map({ run: run('running', { appOffline: true }) }), en)).toBe('Info · Klarix is restarting')
    expect(tip(map({ requestError: err }), en)).toBe('Info · Update check failed')
    expect(tip(map({ run: run('failed') }), en)).toBe('Info · Update failed')
    expect(tip(map({ run: run('rolled_back') }), en)).toBe('Info · Update failed, previous version restored')
    expect(tip(map({ run: run('rollback_failed') }), en)).toBe('Info · Update failed, action needed')
  })

  it('the percentage follows the progress and is 0 at the start', () => {
    expect(tip(map({ run: run('queued') }), de)).toBe('Info · Update wird installiert 0 %')
    expect(tip(map({ run: run('running', { progress: 100 }) }), de)).toBe('Info · Update wird installiert 100 %')
  })

  it('every non-plain state has a distinct tooltip, and every plain state says just "Info" in both languages', () => {
    const uis = [
      map({ status: offer() }), map({ run: run('running', { progress: 3 }) }), map({ run: run('running', { appOffline: true }) }), map({ requestError: err }),
      map({ run: run('failed') }), map({ run: run('rolled_back') }), map({ run: run('rollback_failed') }), map({ run: run('interrupted', { error: { code: 'updater.recovery_skipped', message: 'X.' } }) }),
    ]
    for (const [, t] of langs) expect(new Set(uis.map((u) => tip(u, t))).size).toBe(uis.length)
    const plain = [map({ admin: false }), map({ status: null }), map({ status: status({ status: 'disabled', disabledReason: 'dev' }) }), map({ checking: true }), map(),
      map({ status: status({ currentVersion: '2031.4.2' }), run: run('succeeded') })]
    for (const u of plain) for (const [, t] of langs) expect(tip(u, t)).toBe('Info')
  })
})

describe('updateTexts: hint, status line, detail, main action, check reason', () => {
  const texts = (ui: UpdateUi, t: typeof de, st: UpdateStatus | null = status(), ctx = {}) => updateTexts(ui, st, t, ctx)

  it('hint is the tooltip without "Info · " and empty when plain', () => {
    expect(texts(map(), de).hint).toBe('')
    expect(texts(map({ status: offer() }), de).hint).toBe('Update verfügbar')
    expect(texts(map({ status: offer() }), en).hint).toBe('Update available')
    expect(texts(map({ run: run('running', { progress: 42 }) }), de).hint).toBe('Update wird installiert 42 %')
    expect(texts(map({ requestError: err }), en).hint).toBe('Update check failed')
  })

  it('hidden has no texts at all', () => {
    expect(texts(map({ admin: false }), de)).toEqual({ tooltip: 'Info', hint: '', status: '', detail: '', main: '', checkReason: '' })
  })

  it('unknown: "Noch nicht nach Updates gesucht" and the frequency', () => {
    const ui = map({ status: status({ status: 'never' }) })
    expect(texts(ui, de, status({ status: 'never', checkFrequency: 'daily' }))).toMatchObject({ status: 'Noch nicht nach Updates gesucht', detail: 'Automatische Suche: täglich', main: '' })
    expect(texts(ui, en, status({ status: 'never', checkFrequency: 'manual' })).detail).toBe('Automatic check: off, manually only')
    expect(texts(map({ status: null }), de, null).detail).toBe('Automatische Suche: beim Start und alle 12 Stunden')
  })

  it('dev: status line and the reason of the disabled check button', () => {
    const ui = map({ status: status({ status: 'disabled', disabledReason: 'dev' }) })
    expect(texts(ui, de)).toMatchObject({ status: 'Entwicklungsversion: keine Update-Suche', checkReason: 'In Entwicklungsversionen nicht möglich', main: '' })
    expect(texts(ui, en).checkReason).toBe('Not possible in development builds')
  })

  it('checking and up to date', () => {
    expect(texts(map({ checking: true }), de).status).toBe('Suche nach Updates …')
    expect(texts(map({ checking: true }), en).status).toBe('Checking for updates …')
    const up = texts(map(), de, status({ status: 'up_to_date', checkChannel: 'beta' }))
    expect(up.status).toBe('Klarix ist auf dem neuesten Stand')
    expect(up.detail).toBe('Kanal Beta')
    expect(texts(map(), en, status({ checkChannel: 'nightly' })).detail).toBe('channel Nightly')
    const checked = texts(map(), de, status({ checkedAt: new Date().toISOString() }))
    expect(checked.detail).toMatch(/^Zuletzt geprüft: heute, .+ · Kanal Release$/)
  })

  it('available (one click): version, one-click detail, main "Details"', () => {
    const st = offer()
    const d = texts(map({ status: st }), de, st)
    expect(d.status).toBe('Update verfügbar · 2031.4.2')
    expect(d.detail).toBe('Sicherung, Neustart und Prüfung laufen von selbst (etwa 1–3 Minuten)')
    expect(d.main).toBe('Details')
    const e = texts(map({ status: st }), en, st)
    expect(e.status).toBe('Update available · 2031.4.2')
    expect(e.detail).toBe('Backup, restart and check run by themselves (about 1–3 minutes)')
  })

  it('available (one click) names the release date', () => {
    const st = offer({ latest: { tag: 'v2031.4.2', version: '2031.4.2', display: '2031.4.2', channel: 'release', publishedAt: '2031-04-20T09:00:00Z' } })
    expect(texts(map({ status: st }), de, st).detail).toMatch(/^Veröffentlicht .+ · Sicherung, Neustart/)
  })

  it.each([
    ['docker', { platform: 'docker', command: 'c', install: { mode: 'manual' } }, 'Installation von Hand, Schritte im Fenster', 'Install by hand, steps in the window'],
    ['unraid', { platform: 'unraid', install: { mode: 'platform' } }, 'Über den Docker-Reiter von Unraid', 'Through the Docker tab of Unraid'],
    ['generic', { platform: 'other', install: { mode: 'none' } }, 'Installation von Hand, Schritte im Fenster', 'Install by hand, steps in the window'],
  ] as const)('available, manual (%s)', (_n, over, deText, enText) => {
    const st = offer(over as Partial<UpdateStatus>)
    expect(texts(map({ status: st }), de, st).detail).toBe(deText)
    expect(texts(map({ status: st }), en, st).detail).toBe(enText)
    expect(texts(map({ status: st }), de, st).status).toBe('Update verfügbar · 2031.4.2')
  })

  it('installing: step n of 5 with the row name, who started it, main "Fortschritt anzeigen", check reason', () => {
    const r = run('running', {
      progress: 35, step: 'backup', requestedBy: { userId: 1, userName: 'Ada' }, startedAt: new Date().toISOString(),
      steps: [{ id: 'preflight', state: 'done' }, { id: 'fetch_list', state: 'done' }, { id: 'pull', state: 'done' }, { id: 'stop_app', state: 'done' }, { id: 'backup', state: 'running' }],
    })
    const d = texts(map({ run: r }), de)
    expect(d.status).toBe('Update wird installiert · Schritt 2 von 5: Sicherung')
    expect(d.detail).toMatch(/^Gestartet heute, .+ von Ada · Klarix ist gleich etwa eine Minute nicht erreichbar$/)
    expect(d.main).toBe('Fortschritt anzeigen')
    expect(d.checkReason).toBe('Während der Installation nicht möglich')
    expect(texts(map({ run: r }), en).status).toBe('Installing update · step 2 of 5: Backup')
    expect(texts(map({ run: r }), en).checkReason).toBe('Not possible while installing')
  })

  it('installing: queued run waits for the updater; a run without a start time still has the unreachable hint', () => {
    const q = run('queued')
    expect(texts(map({ run: q }), de).status).toBe('Update wird installiert · wartet auf den Updater')
    expect(texts(map({ run: q }), de).detail).toBe('Klarix ist gleich etwa eine Minute nicht erreichbar')
    expect(texts(map({ run: q }), en).status).toBe('Installing update · waiting for the updater')
  })

  it('installing: first, second ... every row is named in order', () => {
    const names = ['Image laden', 'Sicherung', 'Sicherung prüfen', 'Neustart', 'Funktionsprüfung']
    const steps = ['pull', 'backup', 'backup_verify', 'start_app', 'health'] as const
    steps.forEach((s, i) => {
      const r = run('running', { step: s })
      expect(texts(map({ run: r }), de).status).toBe(`Update wird installiert · Schritt ${i + 1} von 5: ${names[i]}`)
    })
  })

  it('installing during a rollback says that the old state is restored', () => {
    const r = run('running', { step: 'rollback_database' })
    expect(texts(map({ run: r }), de).status).toBe('Update fehlgeschlagen · alter Stand wird wiederhergestellt …')
    expect(texts(map({ run: r }), en).status).toBe('Update failed · restoring the previous state …')
  })

  it('restarting: counter in mm:ss, and the unreachable text after the long wait', () => {
    const ui = map({ run: run('running', { appOffline: true }) })
    expect(texts(ui, de, status(), { restartSeconds: 75 })).toMatchObject({ status: 'Klarix wird neu gestartet …', detail: 'Die Seite verbindet sich von selbst wieder · seit 01:15', main: 'Fortschritt anzeigen' })
    expect(texts(ui, en, status(), { restartSeconds: 5 }).detail).toBe('The page reconnects by itself · for 00:05')
    expect(texts(ui, de, status()).detail).toBe('Die Seite verbindet sich von selbst wieder · seit 00:00')
    const gone = texts(ui, de, status(), { unreachable: true })
    expect(gone.status).toBe('Klarix ist nicht wieder erreichbar')
    expect(gone.detail).toContain('docker compose logs updater')
  })

  it('succeeded: version, time and the backup file; no main action', () => {
    const r = run('succeeded', { finishedAt: new Date().toISOString(), backupFile: 'klarix-2031-05-01.db' })
    const ui = map({ status: status({ currentVersion: '2031.4.2' }), run: r })
    const d = texts(ui, de)
    expect(d.status).toBe('Aktualisiert auf 2031.4.2')
    expect(d.detail).toMatch(/^heute, .+ · Sicherung klarix-2031-05-01\.db$/)
    expect(d.main).toBe('')
    expect(texts(ui, en).status).toBe('Updated to 2031.4.2')
    expect(texts(ui, en).detail).toMatch(/^today, .+ · backup klarix-2031-05-01\.db$/)
  })

  it('check failed: code in the status line, only the first sentence in the detail, main "Details"', () => {
    const ui = map({ requestError: err })
    expect(texts(ui, de)).toMatchObject({ status: 'Update-Suche fehlgeschlagen · update.check_failed', detail: 'Die Suche ist fehlgeschlagen.', main: 'Details' })
    expect(texts(ui, en).status).toBe('Update check failed · update.check_failed')
  })

  it('not installed: "Nichts wurde verändert." plus the short message', () => {
    const ui = map({ run: run('refused', { error: { code: 'updater.disk_space', message: 'Auf dem Server ist zu wenig Platz. Mehr dazu im Protokoll.' } }) })
    expect(texts(ui, de)).toMatchObject({ status: 'Update nicht installiert · updater.disk_space', detail: 'Nichts wurde verändert. Auf dem Server ist zu wenig Platz.', main: 'Details' })
    expect(texts(ui, en).detail).toBe('Nothing was changed. Auf dem Server ist zu wenig Platz.')
    expect(texts(map({ run: run('failed') }), de).detail).toBe('Nichts wurde verändert.')
  })

  it('rolled back: names the old version and the code', () => {
    const ui = map({ run: run('rolled_back', { error: { code: 'updater.health_failed', message: 'Nicht gesund.' } }) })
    expect(texts(ui, de)).toMatchObject({ status: 'Update fehlgeschlagen · 2031.4.1 läuft wieder', detail: 'Daten auf den Stand vor dem Update zurückgesetzt · updater.health_failed', main: 'Details' })
    expect(texts(ui, en).status).toBe('Update failed · 2031.4.1 is running again')
    expect(texts(map({ run: run('interrupted') }), de).detail).toBe('Daten auf den Stand vor dem Update zurückgesetzt')
  })

  it('recovery skipped: says nothing was reset, never "old version is running again"', () => {
    const ui = map({ run: run('interrupted', { error: { code: 'updater.recovery_skipped', message: 'X.' } }) })
    expect(texts(ui, de)).toMatchObject({ status: 'Update unterbrochen · nichts zurückgesetzt', detail: 'Klarix läuft, wie es jetzt eingerichtet ist · updater.recovery_skipped', main: 'Details' })
    expect(texts(ui, en)).toMatchObject({ status: 'Update interrupted · nothing reset', detail: 'Klarix runs as it is set up now · updater.recovery_skipped' })
    expect(tooltipText(ui, de)).toBe('Info · Update unterbrochen, nichts zurückgesetzt')
    expect(tooltipText(ui, en)).toBe('Info · Update interrupted, nothing reset')
  })

  it('rollback failed: operator has to act, instructions in the details', () => {
    const ui = map({ run: run('rollback_failed', { error: { code: 'updater.rollback_failed', message: 'X.' } }) })
    expect(texts(ui, de)).toMatchObject({ status: 'Update fehlgeschlagen · Eingriff nötig', detail: 'Anleitung in den Details', main: 'Details' })
    expect(texts(ui, en)).toMatchObject({ status: 'Update failed · action needed', detail: 'Instructions in the details' })
  })

  it('no state leaves an unreplaced placeholder or an empty status line (both languages)', () => {
    const e = { code: 'updater.x', message: 'Eine Meldung. Mehr.' }
    const cases: Array<[UpdateUi, UpdateStatus | null]> = [
      [map({ status: null }), null], [map({ status: status({ status: 'disabled', disabledReason: 'dev' }) }), status()], [map({ checking: true }), status()], [map(), status()],
      [map({ status: offer() }), offer()], [map({ status: offer({ platform: 'unraid', install: { mode: 'platform' } }) }), offer()],
      [map({ run: run('running', { progress: 9, step: 'pull' }) }), status()], [map({ run: run('running', { appOffline: true }) }), status()],
      [map({ status: status({ currentVersion: '2031.4.2' }), run: run('succeeded') }), status()],
      [map({ requestError: err }), status()], [map({ run: run('failed', { error: e }) }), status()], [map({ run: run('rolled_back', { error: e }) }), status()], [map({ run: run('interrupted', { error: { code: 'updater.recovery_skipped', message: 'X.' } }) }), status()], [map({ run: run('rollback_failed', { error: e }) }), status()],
    ]
    for (const [ui, st] of cases) for (const [, t] of langs) {
      const x = updateTexts(ui, st, t, { restartSeconds: 3 })
      for (const v of Object.values(x)) expect(v).not.toMatch(/\{\{|\bundefined\b|\bNaN\b/)
      expect(x.status).not.toBe('')
      expect(x.tooltip).not.toBe('')
    }
  })
})

describe('formatWhen', () => {
  it('empty for nothing or an invalid date', () => {
    expect(formatWhen(undefined, de)).toBe('')
    expect(formatWhen('not a date', de)).toBe('')
  })
  it('"heute, ..." for now and the short date and time for another day', () => {
    expect(formatWhen(new Date().toISOString(), de)).toMatch(/^heute, /)
    expect(formatWhen(new Date().toISOString(), en)).toMatch(/^today, /)
    const old = formatWhen('2020-01-15T10:30:00Z', de)
    expect(old).not.toMatch(/^heute/)
    expect(old).toContain('2020')
  })
})

describe('updater log hint text', () => {
  it('German and English point to section 16.8 and to the updater log, one sentence each', () => {
    for (const [l, t] of langs) {
      const s = t('updates.manual.updaterHint')
      expect(s, l).toContain('16.8')
      expect(s.trim().endsWith(':'), l).toBe(true)
    }
    expect(de('updates.manual.updaterHint')).toContain('Protokoll des Updaters')
    expect(en('updates.manual.updaterHint')).toContain("updater's log")
  })
})

describe('access denied hint texts', () => {
  it('German and English, complete, mention PUID, PGID and .env, and the admin row has a short text', () => {
    for (const [l, t] of langs) {
      const full = t('updates.manual.accessDenied')
      expect(full, l).toContain('PUID')
      expect(full, l).toContain('PGID')
      expect(full, l).toContain('.env')
      expect(t('updates.manual.accessDeniedShort'), l).toContain('PUID')
    }
    expect(de('updates.manual.accessDenied')).toContain('Der Updater läuft möglicherweise einwandfrei.')
    expect(en('updates.manual.accessDenied')).toContain('The updater may be running fine.')
  })
})

describe('Windows program: texts of the package states', () => {
  const desk = (desktop: NonNullable<UpdateStatus['desktop']>, over: Partial<UpdateStatus> = {}): UpdateStatus =>
    offer({ platform: 'windows-desktop', install: { mode: 'desktop' }, desktop, ...over })
  const ui = (desktop: NonNullable<UpdateStatus['desktop']>) => map({ status: desk(desktop) })

  it('tooltips in German as in the plan', () => {
    expect(tooltipText(ui({ state: 'downloading', percent: 42 }), de)).toBe('Info · Update wird geladen 42 %')
    expect(tooltipText(ui({ state: 'verifying', percent: 100 }), de)).toBe('Info · Update wird geprüft')
    expect(tooltipText(ui({ state: 'ready' }), de)).toBe('Info · Update bereit')
    expect(tooltipText(ui({ state: 'scheduled' }), de)).toBe('Info · Update wird beim Beenden installiert')
    expect(tooltipText(ui({ state: 'failed', error: { code: 'update.desktop.download_failed', message: 'X.' } }), de)).toBe('Info · Update-Download fehlgeschlagen')
  })

  it('tooltips in English', () => {
    expect(tooltipText(ui({ state: 'downloading', percent: 42 }), en)).toBe('Info · Downloading update 42 %')
    expect(tooltipText(ui({ state: 'ready' }), en)).toBe('Info · Update ready')
    expect(tooltipText(ui({ state: 'scheduled' }), en)).toBe('Info · Update will be installed on exit')
  })

  it('the unsupported card says one sentence per reason and has no detail line', () => {
    for (const [l, t] of langs) {
      const dev = updateTexts(ui({ state: 'unsupported', unsupportedReason: 'dev' }), null, t)
      const copy = updateTexts(ui({ state: 'unsupported', unsupportedReason: 'not-installed' }), null, t)
      expect(dev.status, l).not.toBe(copy.status)
      expect(dev.detail, l).toBe('')
      expect(copy.detail, l).toBe('')
    }
    expect(updateTexts(ui({ state: 'unsupported', unsupportedReason: 'dev' }), null, de).status).toBe('Entwicklungsversion: keine Updates.')
  })

  it('ready and scheduled name the version, and a failed newer download adds its hint', () => {
    const ready = updateTexts(ui({ state: 'ready', version: '2031.4.2' }), null, de)
    expect(ready.status).toContain('2031.4.2')
    const withNewer = updateTexts(ui({ state: 'ready', version: '2031.4.2', newerFailed: { version: '2031.4.3', error: null } }), null, de)
    expect(withNewer.detail).toContain('2031.4.3')
    expect(ready.detail).not.toContain('2031.4.3')
  })

  it('downloading shows the percent in the status line', () => {
    expect(updateTexts(ui({ state: 'downloading', percent: 42, bytesTotal: 74_448_896 }), null, de).status).toContain('42')
  })

  it('every desktop key exists in both languages (no key shown as text)', () => {
    const keys = [
      'updates.window.title.downloading', 'updates.window.title.ready', 'updates.window.title.scheduled', 'updates.window.title.download-failed',
      'updates.window.installOnExit', 'updates.window.restartNow', 'updates.window.unschedule', 'updates.restart.title', 'updates.restart.discard',
      'updates.restart.installOnExit', 'updates.restart.cancel', 'updates.restart.none', 'updates.error.restartFailed', 'updates.error.newerFailed',
      'updates.main.restart', 'updates.main.unschedule', 'updates.main.retry',
    ]
    for (const [l, t] of langs) for (const k of keys) expect(t(k), `${l} ${k}`).not.toBe(k)
  })
})
