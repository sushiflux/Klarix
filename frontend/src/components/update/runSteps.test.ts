import { describe, expect, it } from 'vitest'
import type { UpdateRun, UpdateRunState, UpdateRunStep, UpdateStepId } from '../../api/updates'
import { buildRollbackRows, buildUiSteps, currentUiStepNumber, formatClock, formatDuration, isRollbackStep, UI_STEP_IDS, uiStepOf } from './runSteps'

// Nine server steps -> five window rows in the order of a run (pull, backup, verify, restart, health), plus the rollback rows.

const FORWARD: UpdateStepId[] = ['preflight', 'fetch_list', 'pull', 'stop_app', 'backup', 'backup_verify', 'start_app', 'health', 'cleanup']
const t0 = Date.parse('2031-05-01T10:00:00Z')
const iso = (sec: number) => new Date(t0 + sec * 1000).toISOString()

const step = (id: UpdateStepId, state: UpdateRunStep['state'], from?: number, to?: number): UpdateRunStep =>
  ({ id, state, ...(from !== undefined ? { startedAt: iso(from) } : {}), ...(to !== undefined ? { endedAt: iso(to) } : {}) })

/** A run that has finished every forward step before `current` and is working on `current`. */
function runAt(current: UpdateStepId, state: UpdateRunState = 'running', over: Partial<UpdateRun> = {}): UpdateRun {
  const idx = FORWARD.indexOf(current)
  const steps = FORWARD.slice(0, idx).map((id, i) => step(id, 'done', i * 10, i * 10 + 5))
  steps.push(step(current, 'running', idx * 10))
  return { runId: 'r1', state, fromVersion: '2031.4.1', targetVersion: '2031.4.2', step: current, steps, ...over }
}
const states = (run: UpdateRun | null) => buildUiSteps(run).map((s) => s.state)

const SKIPPED = { code: 'updater.recovery_skipped', message: 'Nichts zurückgesetzt.' }

describe('buildUiSteps', () => {
  it('an interrupted run with skipped recovery shows the forward steps as recorded, a step left running as aborted (no spinner)', () => {
    const run = runAt('start_app', 'interrupted', { error: SKIPPED })
    expect(states(run)).toEqual(['done', 'done', 'done', 'fail', 'wait'])
    expect(states({ ...run, steps: run.steps!.map((s) => (s.state === 'running' ? { ...s, state: 'done' as const } : s)) })).toEqual(['done', 'done', 'done', 'done', 'wait'])
  })

  it('a plain interrupted run keeps the running step as it was', () => {
    expect(states(runAt('start_app', 'interrupted'))).toEqual(['done', 'done', 'done', 'run', 'wait'])
  })

  it('always the five rows in the order of D5', () => {
    expect(UI_STEP_IDS).toEqual(['pull', 'backup', 'verify', 'restart', 'health'])
    expect(buildUiSteps(runAt('pull')).map((s) => s.id)).toEqual(['pull', 'backup', 'verify', 'restart', 'health'])
    expect(buildUiSteps(null).map((s) => s.id)).toEqual(['pull', 'backup', 'verify', 'restart', 'health'])
  })

  it('no run or a queued run without steps: everything waits', () => {
    expect(states(null)).toEqual(['wait', 'wait', 'wait', 'wait', 'wait'])
    expect(states({ runId: 'q', state: 'queued', fromVersion: '1', targetVersion: '2', steps: [] })).toEqual(['wait', 'wait', 'wait', 'wait', 'wait'])
  })

  it.each([
    ['preflight', ['run', 'wait', 'wait', 'wait', 'wait']],
    ['fetch_list', ['run', 'wait', 'wait', 'wait', 'wait']],
    ['pull', ['run', 'wait', 'wait', 'wait', 'wait']],
    ['stop_app', ['done', 'run', 'wait', 'wait', 'wait']],
    ['backup', ['done', 'run', 'wait', 'wait', 'wait']],
    ['backup_verify', ['done', 'done', 'run', 'wait', 'wait']],
    ['start_app', ['done', 'done', 'done', 'run', 'wait']],
    ['health', ['done', 'done', 'done', 'done', 'run']],
    ['cleanup', ['done', 'done', 'done', 'done', 'run']],
  ] as const)('a run at server step %s', (current, expected) => {
    expect(states(runAt(current))).toEqual(expected)
  })

  it('works from run.step alone, when the steps list is empty', () => {
    expect(states(runAt('backup_verify', 'running', { steps: [] }))).toEqual(['done', 'done', 'run', 'wait', 'wait'])
    expect(states(runAt('pull', 'running', { steps: undefined }))).toEqual(['run', 'wait', 'wait', 'wait', 'wait'])
  })

  it('a row of two server steps stays running until both are done', () => {
    const run = runAt('backup')
    expect(buildUiSteps(run)[1].state).toBe('run')
    const second = { ...run, steps: run.steps!.map((s) => (s.id === 'backup' ? { ...s, state: 'done' as const } : s)), step: 'backup_verify' as const }
    expect(buildUiSteps(second)[1].state).toBe('done')
  })

  it('a failed server step marks its row as failed and keeps earlier rows done', () => {
    const run = runAt('backup_verify', 'running')
    run.steps = run.steps!.map((s) => (s.id === 'backup_verify' ? { ...s, state: 'failed' as const } : s))
    expect(states({ ...run, state: 'rolled_back' })).toEqual(['done', 'done', 'fail', 'wait', 'wait'])
  })

  it('a refused run: the pre-flight failure fails the first row, the others wait', () => {
    const run: UpdateRun = { runId: 'r', state: 'refused', fromVersion: '1', targetVersion: '2', step: 'preflight', steps: [step('preflight', 'failed', 0, 1)] }
    expect(states(run)).toEqual(['fail', 'wait', 'wait', 'wait', 'wait'])
  })

  it('a failure after the restart: health fails, restart is done', () => {
    const run = runAt('health', 'rolled_back')
    run.steps = run.steps!.map((s) => (s.id === 'health' ? { ...s, state: 'failed' as const } : s))
    expect(states(run)).toEqual(['done', 'done', 'done', 'done', 'fail'])
  })

  it('a rollback in progress keeps the forward rows as they were and shows no run row of its own', () => {
    const run = runAt('health', 'running')
    run.steps = [...run.steps!.map((s) => (s.id === 'health' ? { ...s, state: 'failed' as const } : s)), step('rollback_database', 'running', 100)]
    run.step = 'rollback_database'
    expect(states(run)).toEqual(['done', 'done', 'done', 'done', 'fail'])
  })

  it('succeeded: all five done, with the summed time of each row', () => {
    const run: UpdateRun = {
      runId: 'r', state: 'succeeded', fromVersion: '1', targetVersion: '2',
      steps: [
        step('preflight', 'done', 0, 2), step('fetch_list', 'done', 2, 3), step('pull', 'done', 3, 63),
        step('stop_app', 'done', 63, 66), step('backup', 'done', 66, 96), step('backup_verify', 'done', 96, 130),
        step('start_app', 'done', 130, 140), step('health', 'done', 140, 175), step('cleanup', 'done', 175, 178),
      ],
    }
    const ui = buildUiSteps(run)
    expect(ui.map((s) => s.state)).toEqual(['done', 'done', 'done', 'done', 'done'])
    expect(ui.map((s) => s.durationMs)).toEqual([63_000, 33_000, 34_000, 10_000, 38_000])
  })

  it('succeeded with an unknown time in a row gives no duration for that row only', () => {
    const run: UpdateRun = { runId: 'r', state: 'succeeded', fromVersion: '1', targetVersion: '2', steps: [step('backup_verify', 'done', 0, 4)] }
    const ui = buildUiSteps(run)
    expect(ui.map((s) => s.state)).toEqual(['done', 'done', 'done', 'done', 'done'])
    expect(ui[2].durationMs).toBe(4000)
    expect(ui[0].durationMs).toBeUndefined()
  })

  it('a step with an end before its start has no duration', () => {
    const run: UpdateRun = { runId: 'r', state: 'succeeded', fromVersion: '1', targetVersion: '2', steps: [{ id: 'backup_verify', state: 'done', startedAt: iso(10), endedAt: iso(5) }] }
    expect(buildUiSteps(run)[2].durationMs).toBeUndefined()
  })

  it('skipped server steps count as done', () => {
    const run = runAt('start_app')
    run.steps = run.steps!.map((s) => (s.id === 'fetch_list' ? { ...s, state: 'skipped' as const } : s))
    expect(states(run)).toEqual(['done', 'done', 'done', 'run', 'wait'])
  })
})

describe('buildUiSteps while the app is offline', () => {
  const offline = (run: UpdateRun) => buildUiSteps(run, { offline: true }).map((s) => s.state)

  it('a stale early step (image pull) shows everything before the restart as done and the restart as running', () => {
    expect(offline(runAt('pull'))).toEqual(['done', 'done', 'done', 'run', 'wait'])
    expect(offline(runAt('preflight', 'running', { steps: [] }))).toEqual(['done', 'done', 'done', 'run', 'wait'])
    expect(offline(runAt('backup_verify'))).toEqual(['done', 'done', 'done', 'run', 'wait'])
    expect(offline({ ...runAt('pull'), state: 'queued' })).toEqual(['done', 'done', 'done', 'run', 'wait'])
  })

  it('follows the last known server step when it is the restart or later', () => {
    expect(offline(runAt('start_app'))).toEqual(['done', 'done', 'done', 'run', 'wait'])
    expect(offline(runAt('health'))).toEqual(['done', 'done', 'done', 'done', 'run'])
  })

  it('does not touch finished runs or rollbacks', () => {
    expect(offline(runAt('pull', 'rolled_back'))).toEqual(states(runAt('pull', 'rolled_back')))
    const rb = runAt('health')
    rb.steps = [...rb.steps!.map((s) => (s.id === 'health' ? { ...s, state: 'failed' as const } : s)), step('rollback_database', 'running', 100)]
    rb.step = 'rollback_database'
    expect(offline(rb)).toEqual(['done', 'done', 'done', 'done', 'fail'])
  })

  it('without the offline flag nothing changes', () => {
    expect(states(runAt('pull'))).toEqual(['run', 'wait', 'wait', 'wait', 'wait'])
  })
})

describe('currentUiStepNumber ("Schritt 2 von 5")', () => {
  it('is the 1-based running row', () => {
    expect(currentUiStepNumber(buildUiSteps(runAt('pull')))).toBe(1)
    expect(currentUiStepNumber(buildUiSteps(runAt('backup')))).toBe(2)
    expect(currentUiStepNumber(buildUiSteps(runAt('health')))).toBe(5)
  })
  it('is 0 while nothing runs yet (queued)', () => {
    expect(currentUiStepNumber(buildUiSteps(null))).toBe(0)
  })
  it('is the last finished row when none runs and some wait, and 5 when all are done', () => {
    expect(currentUiStepNumber([{ id: 'pull', state: 'done' }, { id: 'backup', state: 'done' }, { id: 'verify', state: 'wait' }, { id: 'restart', state: 'wait' }, { id: 'health', state: 'wait' }])).toBe(2)
    expect(currentUiStepNumber(UI_STEP_IDS.map((id) => ({ id, state: 'done' as const })))).toBe(5)
  })
})

describe('server step to window row', () => {
  it('maps every forward step; rollback steps and undefined to null', () => {
    expect(FORWARD.map((s) => uiStepOf(s))).toEqual(['pull', 'pull', 'pull', 'backup', 'backup', 'verify', 'restart', 'health', 'health'])
    expect(uiStepOf('rollback_image')).toBeNull()
    expect(uiStepOf('rollback_database')).toBeNull()
    expect(uiStepOf('rollback_health')).toBeNull()
    expect(uiStepOf(undefined)).toBeNull()
  })
  it('isRollbackStep', () => {
    for (const id of ['rollback_image', 'rollback_database', 'rollback_health'] as const) expect(isRollbackStep(id)).toBe(true)
    for (const id of FORWARD) expect(isRollbackStep(id)).toBe(false)
    expect(isRollbackStep(undefined)).toBe(false)
  })
})

describe('buildRollbackRows', () => {
  const base: UpdateRun = { runId: 'r', state: 'running', fromVersion: '1', targetVersion: '2' }

  it('is empty while nothing went wrong, and for no run', () => {
    expect(buildRollbackRows(null)).toEqual([])
    expect(buildRollbackRows(undefined)).toEqual([])
    expect(buildRollbackRows(runAt('backup'))).toEqual([])
    expect(buildRollbackRows({ ...base, state: 'succeeded', steps: [step('cleanup', 'done')] })).toEqual([])
    expect(buildRollbackRows({ ...base, state: 'refused', steps: [step('preflight', 'failed')] })).toEqual([])
    expect(buildRollbackRows({ ...base, state: 'failed', steps: [step('pull', 'failed')] })).toEqual([])
  })

  it('a run the updater skipped the recovery for lists no rollback rows', () => {
    const run: UpdateRun = { ...base, state: 'interrupted', error: SKIPPED, steps: [step('start_app', 'running')], step: 'start_app' }
    expect(buildRollbackRows(run)).toEqual([])
  })

  it('a rolled-back run without rollback steps shows both rows done', () => {
    expect(buildRollbackRows({ ...base, state: 'rolled_back' })).toEqual([{ id: 'database', state: 'done' }, { id: 'image', state: 'done' }])
    expect(buildRollbackRows({ ...base, state: 'interrupted' })).toEqual([{ id: 'database', state: 'done' }, { id: 'image', state: 'done' }])
  })

  it('a rollback in progress: database running, image waits', () => {
    const run: UpdateRun = { ...base, step: 'rollback_database', steps: [step('health', 'failed'), step('rollback_database', 'running')] }
    expect(buildRollbackRows(run)).toEqual([{ id: 'database', state: 'run' }, { id: 'image', state: 'wait' }])
  })

  it('a rollback in progress: database done, image running', () => {
    const run: UpdateRun = { ...base, step: 'rollback_image', steps: [step('rollback_database', 'done'), step('rollback_image', 'running')] }
    expect(buildRollbackRows(run)).toEqual([{ id: 'database', state: 'done' }, { id: 'image', state: 'run' }])
  })

  it('the image row covers rollback_image and rollback_health', () => {
    const run: UpdateRun = { ...base, state: 'rolled_back', steps: [step('rollback_database', 'done'), step('rollback_image', 'done'), step('rollback_health', 'running')], step: 'rollback_health' }
    expect(buildRollbackRows(run)).toEqual([{ id: 'database', state: 'done' }, { id: 'image', state: 'run' }])
    const done: UpdateRun = { ...run, steps: [step('rollback_database', 'done'), step('rollback_image', 'done'), step('rollback_health', 'done')], step: undefined }
    expect(buildRollbackRows(done)).toEqual([{ id: 'database', state: 'done' }, { id: 'image', state: 'done' }])
  })

  it('a failed rollback step marks its row failed', () => {
    const run: UpdateRun = { ...base, state: 'rollback_failed', steps: [step('rollback_database', 'failed')] }
    expect(buildRollbackRows(run)).toEqual([{ id: 'database', state: 'fail' }, { id: 'image', state: 'wait' }])
    const second: UpdateRun = { ...base, state: 'rollback_failed', steps: [step('rollback_database', 'done'), step('rollback_image', 'failed')] }
    expect(buildRollbackRows(second)).toEqual([{ id: 'database', state: 'done' }, { id: 'image', state: 'fail' }])
  })

  it('rollback_failed without any rollback step still returns both rows, waiting', () => {
    expect(buildRollbackRows({ ...base, state: 'rollback_failed' })).toEqual([{ id: 'database', state: 'wait' }, { id: 'image', state: 'wait' }])
  })
})

describe('time formats', () => {
  it('formatDuration: seconds under a minute, m:ss above', () => {
    expect(formatDuration(0)).toBe('0 s')
    expect(formatDuration(12_400)).toBe('12 s')
    expect(formatDuration(59_400)).toBe('59 s')
    expect(formatDuration(60_000)).toBe('1:00')
    expect(formatDuration(102_000)).toBe('1:42')
    expect(formatDuration(-5000)).toBe('0 s')
  })
  it('formatClock: mm:ss, never negative', () => {
    expect(formatClock(0)).toBe('00:00')
    expect(formatClock(7)).toBe('00:07')
    expect(formatClock(75.9)).toBe('01:15')
    expect(formatClock(3600)).toBe('60:00')
    expect(formatClock(-3)).toBe('00:00')
  })
})
