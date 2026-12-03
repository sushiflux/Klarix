import { describe, expect, it } from 'vitest'
import type { UpdateRun, UpdateRunState, UpdateStatus } from '../../api/updates'
import { HIDDEN_UI, installMode, isRunActive, isRunFinished, mapUpdateState, progressOf, type UpdateInputs, type UpdateUi, type UpdateUiState } from './updateState'

// Rows of the state table in plan section 3 / rule "Notice: the info icon". All names and versions are invented.

const status = (over: Partial<UpdateStatus> = {}): UpdateStatus => ({
  status: 'up_to_date', currentVersion: '2031.4.1', currentDisplay: '2031.4.1', currentChannel: 'release', updateAvailable: false,
  platform: 'docker', install: { mode: 'one_click' }, ...over,
})
const offer = (over: Partial<UpdateStatus> = {}): UpdateStatus =>
  status({ status: 'update_available', updateAvailable: true, latest: { tag: 'v2031.4.2', version: '2031.4.2', display: '2031.4.2', channel: 'release' }, ...over })
const run = (state: UpdateRunState, over: Partial<UpdateRun> = {}): UpdateRun => ({ runId: 'run-aaa', state, fromVersion: '2031.4.1', targetVersion: '2031.4.2', ...over })
const input = (over: Partial<UpdateInputs> = {}): UpdateInputs => ({
  admin: true, status: status(), run: null, checking: false, requestError: null, connectionLost: false, ...over,
})
const map = (over: Partial<UpdateInputs> = {}) => mapUpdateState(input(over))
const err = { code: 'update.check_failed', message: 'Die Suche ist fehlgeschlagen. Zweiter Satz.', errorId: 'ABCDEF0123' }

describe('mapUpdateState: every state', () => {
  it('hidden: a non-administrator gets the plain icon and nothing else, whatever the server says', () => {
    for (const s of [offer(), status(), null]) {
      const ui = map({ admin: false, status: s, run: run('running') })
      expect(ui.state).toBe('hidden')
      expect(ui.mark).toBe('plain')
      expect(ui.tooltip).toBe('info')
      expect(ui.hasWindow).toBe(false)
      expect(ui.filled).toBe('none')
      expect(ui.main).toBeNull()
    }
    expect(HIDDEN_UI.state).toBe('hidden')
  })

  it('installing: ring with progress and dot, check disabled with its reason, one filled main button', () => {
    for (const state of ['queued', 'running'] as const) {
      const ui = map({ run: run(state, { progress: 42 }) })
      expect(ui.state).toBe('installing')
      expect(ui.mark).toBe('ring-dot')
      expect(ui.progress).toBe(42)
      expect(ui.indeterminate).toBe(false)
      expect(ui.spin).toBe(true)
      expect(ui.tooltip).toBe('installing')
      expect(ui.filled).toBe('main')
      expect(ui.main).toBe('progress')
      expect(ui.check).toBe('disabled')
      expect(ui.checkDisabledReason).toBe('installing')
      expect(ui.hasWindow).toBe(true)
      expect(ui.version).toBe('2031.4.2')
    }
  })

  it('installing: progress is clamped to 0..100 and missing progress counts as 0', () => {
    expect(map({ run: run('running', { progress: 140 }) }).progress).toBe(100)
    expect(map({ run: run('running', { progress: -5 }) }).progress).toBe(0)
    expect(map({ run: run('running', { progress: undefined }) }).progress).toBe(0)
    expect(map({ run: run('running', { progress: 41.6 }) }).progress).toBe(42)
  })

  it('restarting: appOffline or a lost connection during an active run', () => {
    for (const ui of [map({ run: run('running', { appOffline: true }) }), map({ run: run('running'), connectionLost: true }), map({ run: run('queued'), connectionLost: true })]) {
      expect(ui.state).toBe('restarting')
      expect(ui.mark).toBe('ring-spin-dot')
      expect(ui.indeterminate).toBe(true)
      expect(ui.progress).toBeNull()
      expect(ui.tooltip).toBe('restarting')
      expect(ui.filled).toBe('main')
      expect(ui.main).toBe('progress')
      expect(ui.check).toBe('disabled')
      expect(ui.checkDisabledReason).toBe('installing')
    }
  })

  it('a lost connection without an active run is not a restart', () => {
    expect(map({ run: null, connectionLost: true }).state).toBe('up-to-date')
    expect(map({ run: run('succeeded'), connectionLost: true, ackedRunId: 'run-aaa' }).state).toBe('up-to-date')
  })

  it('checking: own request or the server flag; the check button is busy and the only filled one', () => {
    for (const ui of [map({ checking: true }), map({ status: status({ checking: true }) })]) {
      expect(ui.state).toBe('checking')
      expect(ui.mark).toBe('plain')
      expect(ui.spin).toBe(true)
      expect(ui.check).toBe('busy')
      expect(ui.filled).toBe('check')
      expect(ui.tooltip).toBe('info')
    }
  })

  it('check-failed: own request failed gives the triangle with the complete error', () => {
    const ui = map({ requestError: err })
    expect(ui.state).toBe('check-failed')
    expect(ui.mark).toBe('warn')
    expect(ui.tooltip).toBe('checkFailed')
    expect(ui.filled).toBe('main')
    expect(ui.main).toBe('details')
    expect(ui.hasWindow).toBe(true)
    expect(ui.error).toEqual({ ...err, source: 'check' })
  })

  it('check-failed: a server error of a manual check gives the triangle', () => {
    const ui = map({ status: status({ status: 'error', error: err, errorSource: 'manual' }) })
    expect(ui.state).toBe('check-failed')
    expect(ui.mark).toBe('warn')
    expect(ui.error?.code).toBe('update.check_failed')
    expect(ui.error?.source).toBe('check')
  })

  it('an automatic check failure shows NO triangle (rule: "An automatic check that fails shows nothing")', () => {
    const ui = map({ status: status({ status: 'error', error: err, errorSource: 'automatic' }) })
    expect(ui.state).not.toBe('check-failed')
    expect(ui.mark).toBe('plain')
    expect(ui.tooltip).toBe('info')
    expect(ui.state).toBe('unknown')
    expect(ui.filled).toBe('check')
  })

  it('succeeded: plain icon, no filled button, no main action, until acknowledged', () => {
    const ui = map({ status: status({ currentVersion: '2031.4.2' }), run: run('succeeded', { finishedAt: '2031-05-01T10:00:00Z' }) })
    expect(ui.state).toBe('succeeded')
    expect(ui.mark).toBe('plain')
    expect(ui.tooltip).toBe('info')
    expect(ui.filled).toBe('none')
    expect(ui.main).toBeNull()
    expect(ui.check).toBe('enabled')
    expect(ui.version).toBe('2031.4.2')
  })

  it('succeeded: an acknowledged run disappears and the check result shows', () => {
    const ui = map({ status: status({ currentVersion: '2031.4.2' }), run: run('succeeded'), ackedRunId: 'run-aaa' })
    expect(ui.state).toBe('up-to-date')
    // another run id is not acknowledged
    expect(map({ status: status({ currentVersion: '2031.4.2' }), run: run('succeeded'), ackedRunId: 'run-bbb' }).state).toBe('succeeded')
  })

  it('succeeded does not hide a newer offer or a different installed version', () => {
    expect(map({ status: offer({ currentVersion: '2031.4.2' }), run: run('succeeded') }).state).toBe('available')
    expect(map({ status: status({ currentVersion: '2031.4.1' }), run: run('succeeded') }).state).not.toBe('succeeded')
  })

  it.each(['refused', 'failed'] as const)('not-installed: run %s', (state) => {
    const e = { code: 'updater.disk_space', message: 'Zu wenig Platz. Nichts verändert.' }
    const ui = map({ status: offer(), run: run(state, { error: e }) })
    expect(ui.state).toBe('not-installed')
    expect(ui.mark).toBe('warn')
    expect(ui.tooltip).toBe('notInstalled')
    expect(ui.filled).toBe('main')
    expect(ui.main).toBe('details')
    expect(ui.hasWindow).toBe(true)
    expect(ui.error).toEqual({ ...e, source: 'run' })
  })

  it('recovery-skipped: an interrupted run with the code updater.recovery_skipped', () => {
    const e = { code: 'updater.recovery_skipped', message: 'Nichts zurückgesetzt (installation_changed).' }
    const ui = map({ status: offer(), run: run('interrupted', { error: e }) })
    expect(ui.state).toBe('recovery-skipped')
    expect(ui.mark).toBe('warn')
    expect(ui.tone).toBe('warning')
    expect(ui.icon).toBe('alert')
    expect(ui.tooltip).toBe('recoverySkipped')
    expect(ui.filled).toBe('main')
    expect(ui.main).toBe('details')
    expect(ui.hasWindow).toBe(true)
    expect(ui.error).toEqual({ ...e, source: 'run' })
  })

  it('a plain interrupted run and another run state with that code keep their old states', () => {
    expect(map({ run: run('interrupted') }).state).toBe('rolled-back')
    expect(map({ run: run('interrupted', { error: { code: 'updater.health_failed', message: 'X.' } }) }).state).toBe('rolled-back')
    expect(map({ run: run('rolled_back', { error: { code: 'updater.recovery_skipped', message: 'X.' } }) }).state).toBe('rolled-back')
  })

  it.each(['rolled_back', 'interrupted'] as const)('rolled-back: run %s', (state) => {
    const ui = map({ status: offer(), run: run(state, { error: { code: 'updater.health_failed', message: 'Nicht gesund.' } }) })
    expect(ui.state).toBe('rolled-back')
    expect(ui.mark).toBe('warn')
    expect(ui.tooltip).toBe('rolledBack')
    expect(ui.filled).toBe('main')
    expect(ui.main).toBe('details')
    expect(ui.error?.source).toBe('run')
  })

  it('rollback-failed: triangle, details, own tooltip', () => {
    const ui = map({ run: run('rollback_failed', { error: { code: 'updater.rollback_failed', message: 'Eingriff nötig.' } }) })
    expect(ui.state).toBe('rollback-failed')
    expect(ui.mark).toBe('warn')
    expect(ui.tooltip).toBe('rollbackFailed')
    expect(ui.main).toBe('details')
    expect(ui.filled).toBe('main')
  })

  it('a failed run without an error object still maps, with error null', () => {
    expect(map({ run: run('failed') }).error).toBeNull()
  })

  it('dev: plain icon, no filled button, check disabled with the reason dev', () => {
    const ui = map({ status: status({ status: 'disabled', disabledReason: 'dev', platform: 'other', install: undefined }) })
    expect(ui.state).toBe('dev')
    expect(ui.mark).toBe('plain')
    expect(ui.filled).toBe('none')
    expect(ui.check).toBe('disabled')
    expect(ui.checkDisabledReason).toBe('dev')
  })

  it('up-to-date: plain icon, no filled button, check enabled', () => {
    const ui = map()
    expect(ui.state).toBe('up-to-date')
    expect(ui.mark).toBe('plain')
    expect(ui.filled).toBe('none')
    expect(ui.main).toBeNull()
    expect(ui.check).toBe('enabled')
    expect(ui.tooltip).toBe('info')
  })

  it('available (one click): dot, details is the filled button', () => {
    const ui = map({ status: offer() })
    expect(ui.state).toBe('available')
    expect(ui.mark).toBe('dot')
    expect(ui.tooltip).toBe('available')
    expect(ui.filled).toBe('main')
    expect(ui.main).toBe('details')
    expect(ui.check).toBe('enabled')
    expect(ui.hasWindow).toBe(true)
    expect(ui.version).toBe('2031.4.2')
  })

  it.each([
    ['Compose without updater', { platform: 'docker', command: 'docker compose pull && docker compose up -d', install: { mode: 'manual' } }, 'docker'],
    ['Unraid', { platform: 'unraid', install: { mode: 'platform' } }, 'unraid'],
    ['other', { platform: 'other', install: { mode: 'none' } }, 'generic'],
  ] as const)('available-manual: %s', (_n, over, kind) => {
    const ui = map({ status: offer(over as Partial<UpdateStatus>) })
    expect(ui.state).toBe('available-manual')
    expect(ui.mark).toBe('dot')
    expect(ui.filled).toBe('main')
    expect(ui.main).toBe('details')
    expect(ui.steps.kind).toBe(kind)
  })

  it('unknown: never checked, no status yet; the check button is the filled one', () => {
    for (const s of [status({ status: 'never' }), null]) {
      const ui = map({ status: s })
      expect(ui.state).toBe('unknown')
      expect(ui.mark).toBe('plain')
      expect(ui.filled).toBe('check')
      expect(ui.main).toBeNull()
      expect(ui.check).toBe('enabled')
    }
  })

  it('loading: before the first answer a calm placeholder, no filled button, no mark, no window, nothing claimed', () => {
    const ui = map({ status: null, loaded: false })
    expect(ui.state).toBe('loading')
    expect(ui.mark).toBe('plain')
    expect(ui.tooltip).toBe('info')
    expect(ui.filled).toBe('none')
    expect(ui.main).toBeNull()
    expect(ui.hasWindow).toBe(false)
    expect(ui.progress).toBeNull()
    expect(ui.check).toBe('disabled')
    expect(ui.checkDisabledReason).toBeUndefined()
  })

  it('loading ends with the first answer: failure or "never checked" is unknown, a status is shown as before', () => {
    expect(map({ status: null, loaded: true }).state).toBe('unknown')
    expect(map({ status: null }).state).toBe('unknown')
    expect(map({ status: offer(), loaded: false }).state).toBe('available')
    expect(map({ status: null, loaded: false, run: run('running') }).state).toBe('installing')
  })

  it('loading never applies to a non-administrator', () => {
    expect(map({ admin: false, status: null, loaded: false }).state).toBe('hidden')
  })

  it('an offer without latest is unknown, not a dot without a version', () => {
    expect(map({ status: status({ status: 'update_available', updateAvailable: true }) }).state).toBe('unknown')
  })
})

describe('mapUpdateState: ranking', () => {
  const failedStatus = status({ status: 'error', error: err, errorSource: 'manual' })

  it('installing beats checking, errors and old results', () => {
    expect(map({ run: run('running'), checking: true, requestError: err }).state).toBe('installing')
    expect(map({ run: run('running'), status: failedStatus }).state).toBe('installing')
  })
  it('restarting beats checking', () => {
    expect(map({ run: run('running', { appOffline: true }), checking: true }).state).toBe('restarting')
  })
  it('checking beats check-failed and a finished run', () => {
    expect(map({ checking: true, requestError: err }).state).toBe('checking')
    expect(map({ checking: true, run: run('failed') }).state).toBe('checking')
  })
  it('check-failed beats a finished run and the offer', () => {
    expect(map({ requestError: err, run: run('rolled_back') }).state).toBe('check-failed')
    expect(map({ status: failedStatus, run: run('succeeded') }).state).toBe('check-failed')
  })
  it('a finished run beats the offer and up-to-date', () => {
    expect(map({ status: offer(), run: run('rolled_back') }).state).toBe('rolled-back')
    expect(map({ run: run('failed') }).state).toBe('not-installed')
  })
  it('an acknowledged failed run no longer shows', () => {
    expect(map({ status: offer(), run: run('failed'), ackedRunId: 'run-aaa' }).state).toBe('available')
    expect(map({ run: run('rolled_back'), ackedRunId: 'run-aaa' }).state).toBe('up-to-date')
  })
  it('an idle run is neither active nor finished', () => {
    expect(map({ run: run('idle') }).state).toBe('up-to-date')
  })
})

describe('mapUpdateState: invariants over all states', () => {
  const all: Array<[UpdateUiState, UpdateUi]> = [
    ['hidden', map({ admin: false })],
    ['unknown', map({ status: null })],
    ['dev', map({ status: status({ status: 'disabled', disabledReason: 'dev' }) })],
    ['checking', map({ checking: true })],
    ['up-to-date', map()],
    ['available', map({ status: offer() })],
    ['available-manual', map({ status: offer({ platform: 'unraid', install: { mode: 'platform' } }) })],
    ['installing', map({ run: run('running', { progress: 10 }) })],
    ['restarting', map({ run: run('running', { appOffline: true }) })],
    ['succeeded', map({ status: status({ currentVersion: '2031.4.2' }), run: run('succeeded') })],
    ['check-failed', map({ requestError: err })],
    ['not-installed', map({ run: run('refused') })],
    ['rolled-back', map({ run: run('rolled_back') })],
    ['recovery-skipped', map({ run: run('interrupted', { error: { code: 'updater.recovery_skipped', message: 'X.' } }) })],
    ['rollback-failed', map({ run: run('rollback_failed') })],
  ]

  it('each input produces the state it is labelled with, all fifteen', () => {
    for (const [s, u] of all) expect(u.state).toBe(s)
    expect(new Set(all.map(([s]) => s)).size).toBe(15)
  })

  it.each(all)('%s: at most one filled button; "check" filled only while nothing is known or a check runs', (state, ui) => {
    expect(['check', 'main', 'none']).toContain(ui.filled)
    if (ui.filled === 'main') expect(ui.main).not.toBeNull()
    if (ui.filled === 'check') expect(['unknown', 'checking']).toContain(state)
    if (ui.main !== null) expect(ui.filled).toBe('main')
  })

  it('no filled button in dev, up-to-date and succeeded', () => {
    for (const s of ['dev', 'up-to-date', 'succeeded'] as const) expect(all.find(([n]) => n === s)![1].filled).toBe('none')
  })

  it('the check button is disabled exactly in dev, installing and restarting, each with a reason', () => {
    for (const [state, ui] of all) {
      const disabled = ['dev', 'installing', 'restarting'].includes(state)
      expect(ui.check === 'disabled').toBe(disabled)
      expect(ui.checkDisabledReason !== undefined).toBe(disabled)
    }
    expect(all.find(([n]) => n === 'dev')![1].checkDisabledReason).toBe('dev')
    expect(all.find(([n]) => n === 'installing')![1].checkDisabledReason).toBe('installing')
    expect(all.find(([n]) => n === 'restarting')![1].checkDisabledReason).toBe('installing')
  })

  it('marks: triangle only for failures, ring only while a run is active, dot only for an offer or a run', () => {
    const markOf = (s: UpdateUiState) => all.find(([n]) => n === s)![1].mark
    for (const s of ['hidden', 'unknown', 'dev', 'checking', 'up-to-date', 'succeeded'] as const) expect(markOf(s)).toBe('plain')
    expect(markOf('available')).toBe('dot')
    expect(markOf('available-manual')).toBe('dot')
    expect(markOf('installing')).toBe('ring-dot')
    expect(markOf('restarting')).toBe('ring-spin-dot')
    for (const s of ['check-failed', 'not-installed', 'rolled-back', 'recovery-skipped', 'rollback-failed'] as const) expect(markOf(s)).toBe('warn')
  })

  it('the tooltip key is "info" exactly for the plain marks', () => {
    for (const [, ui] of all) expect(ui.tooltip === 'info').toBe(ui.mark === 'plain')
  })

  it('progress is a number only while installing', () => {
    for (const [state, ui] of all) expect(ui.progress !== null).toBe(state === 'installing')
    expect(progressOf({ progress: null })).toBe(0)
    expect(progressOf({ progress: 7 })).toBe(7)
  })

  it('every state with a main action has a window; hidden/unknown/dev/checking/up-to-date have none', () => {
    for (const [state, ui] of all) {
      if (ui.main !== null) expect(ui.hasWindow).toBe(true)
      expect(ui.hasWindow).toBe(!['hidden', 'unknown', 'dev', 'checking', 'up-to-date'].includes(state))
    }
  })
})

describe('helpers', () => {
  it('isRunActive / isRunFinished', () => {
    expect(isRunActive(null)).toBe(false)
    expect(isRunActive(run('queued'))).toBe(true)
    expect(isRunActive(run('running'))).toBe(true)
    expect(isRunActive(run('idle'))).toBe(false)
    for (const s of ['succeeded', 'refused', 'failed', 'rolled_back', 'interrupted', 'rollback_failed'] as const) {
      expect(isRunFinished(run(s))).toBe(true)
      expect(isRunActive(run(s))).toBe(false)
    }
    expect(isRunFinished(run('running'))).toBe(false)
    expect(isRunFinished(run('idle'))).toBe(false)
    expect(isRunFinished(undefined)).toBe(false)
  })

  it('installMode: the server value wins; an older backend is derived from the platform', () => {
    expect(installMode(status({ install: { mode: 'one_click' } }))).toBe('one_click')
    expect(installMode(status({ platform: 'docker', install: undefined }))).toBe('manual')
    expect(installMode(status({ platform: 'unraid', install: undefined }))).toBe('platform')
    expect(installMode(status({ platform: 'windows-desktop', install: undefined }))).toBe('desktop')
    expect(installMode(status({ platform: 'other', install: undefined }))).toBe('none')
    expect(installMode(null)).toBe('none')
  })
})

describe('updater access denied (install.updater.problem)', () => {
  it('stays an available-manual docker offer; the problem reaches the window through the status', () => {
    const s = offer({ platform: 'docker', command: 'docker compose pull && docker compose up -d', install: { mode: 'manual', updater: { present: false, protocolOk: false, ready: false, problem: 'access_denied' } } })
    const ui = map({ status: s })
    expect(ui.state).toBe('available-manual')
    expect(ui.steps.kind).toBe('docker')
    expect(s.install?.updater?.problem).toBe('access_denied')
  })
})

describe('Windows program: states of the package (contract 4.3)', () => {
  const desk = (desktop: NonNullable<UpdateStatus['desktop']>, over: Partial<UpdateStatus> = {}): UpdateStatus =>
    offer({ platform: 'windows-desktop', install: { mode: 'desktop' }, desktop, ...over })
  const failedError = { code: 'update.desktop.checksum_failed', message: 'Die Prüfsumme stimmt nicht. Zweiter Satz.', errorId: 'ABCDEF0123' }

  it('idle with an offer: available-desktop with the details window and the progress button', () => {
    const ui = map({ status: desk({ state: 'idle', version: '2031.4.2' }) })
    expect(ui.state).toBe('available-desktop')
    expect(ui.mark).toBe('dot')
    expect(ui.main).toBe('progress')
    expect(ui.hasWindow).toBe(true)
    expect(ui.mode).toBe('desktop')
  })

  it('downloading: ring with the percent, check disabled with its reason', () => {
    const ui = map({ status: desk({ state: 'downloading', percent: 41.6 }) })
    expect(ui.state).toBe('downloading')
    expect(ui.mark).toBe('ring-dot')
    expect(ui.progress).toBe(42)
    expect(ui.tooltip).toBe('downloading')
    expect(ui.check).toBe('disabled')
    expect(ui.checkDisabledReason).toBe('downloading')
    expect(ui.filled).toBe('main')
  })

  it('verifying: full ring, 100 percent, check disabled', () => {
    const ui = map({ status: desk({ state: 'verifying', percent: 100 }) })
    expect(ui.state).toBe('verifying')
    expect(ui.mark).toBe('ring-full')
    expect(ui.progress).toBe(100)
    expect(ui.checkDisabledReason).toBe('verifying')
  })

  it('ready: ring with a check, "Jetzt neu starten" is the filled button, checking stays possible', () => {
    const ui = map({ status: desk({ state: 'ready', version: '2031.4.2' }) })
    expect(ui.state).toBe('ready')
    expect(ui.mark).toBe('ring-check')
    expect(ui.main).toBe('restart')
    expect(ui.filled).toBe('main')
    expect(ui.check).toBe('enabled')
    expect(ui.tooltip).toBe('ready')
  })

  it('ready keeps its card while a check runs, the check button shows the spinner', () => {
    const ui = map({ status: desk({ state: 'ready' }), checking: true })
    expect(ui.state).toBe('ready')
    expect(ui.check).toBe('busy')
  })

  it('scheduled: empty ring, "Vormerkung aufheben" as the main action', () => {
    const ui = map({ status: desk({ state: 'scheduled' }) })
    expect(ui.state).toBe('scheduled')
    expect(ui.mark).toBe('hollow')
    expect(ui.main).toBe('unschedule')
    expect(ui.tooltip).toBe('scheduled')
  })

  it('failed: warning with the complete error and "Erneut versuchen"', () => {
    const ui = map({ status: desk({ state: 'failed', error: failedError }) })
    expect(ui.state).toBe('download-failed')
    expect(ui.mark).toBe('warn')
    expect(ui.main).toBe('retry')
    expect(ui.error).toMatchObject({ code: 'update.desktop.checksum_failed', source: 'check' })
    expect(ui.tooltip).toBe('downloadFailed')
  })

  it('failed without an error object is not claimed as a failure', () => {
    expect(map({ status: desk({ state: 'failed', error: null }) }).state).not.toBe('download-failed')
  })

  it('unsupported: no dot, no window, the check is off with the reason', () => {
    const dev = map({ status: desk({ state: 'unsupported', unsupportedReason: 'dev' }) })
    expect(dev.state).toBe('unsupported')
    expect(dev.mark).toBe('plain')
    expect(dev.hasWindow).toBe(false)
    expect(dev.check).toBe('disabled')
    expect(dev.checkDisabledReason).toBe('dev')
    expect(map({ status: desk({ state: 'unsupported', unsupportedReason: 'not-installed' }) }).checkDisabledReason).toBe('notInstalled')
  })

  it('disabled with reason not-installed maps to unsupported even without the desktop block', () => {
    const ui = map({ status: status({ status: 'disabled', disabledReason: 'not-installed', platform: 'windows-desktop', updateAvailable: false, latest: undefined, checkedAt: undefined }) })
    expect(ui.state).toBe('unsupported')
    expect(ui.hasWindow).toBe(false)
    expect(ui.check).toBe('disabled')
    expect(ui.checkDisabledReason).toBe('notInstalled')
    expect(ui.desktop?.unsupportedReason).toBe('not-installed')
  })

  it('a failed manual check wins over a ready package', () => {
    const ui = map({ status: desk({ state: 'ready' }), requestError: err })
    expect(ui.state).toBe('check-failed')
  })

  it('a non-administrator sees nothing of the package', () => {
    expect(map({ admin: false, status: desk({ state: 'ready' }) }).state).toBe('hidden')
  })
})
