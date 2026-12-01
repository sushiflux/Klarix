import type { UpdateRun, UpdateRunStep, UpdateStepId } from '../../api/updates'

// The updater reports nine steps (plus three of a rollback). The window shows five, in the order of the plan (D5): the image is pulled
// while Klarix still runs, from the backup on Klarix is not reachable. Pure, no React.

export type UiStepId = 'pull' | 'backup' | 'verify' | 'restart' | 'health'
export type UiStepState = 'wait' | 'run' | 'done' | 'fail'

export interface UiStep {
  id: UiStepId
  state: UiStepState
  /** Time the step took, only for a finished one. */
  durationMs?: number
}

/** The two things a rollback does, shown below the five steps once a run failed after the start. */
export type RollbackRowId = 'database' | 'image'
export type RollbackRowState = 'wait' | 'run' | 'done' | 'fail'
export interface RollbackRow {
  id: RollbackRowId
  state: RollbackRowState
}

export const UI_STEP_IDS: readonly UiStepId[] = ['pull', 'backup', 'verify', 'restart', 'health']

const FORWARD: readonly UpdateStepId[] = ['preflight', 'fetch_list', 'pull', 'stop_app', 'backup', 'backup_verify', 'start_app', 'health', 'cleanup']
const GROUPS: Record<UiStepId, readonly UpdateStepId[]> = {
  pull: ['preflight', 'fetch_list', 'pull'],
  backup: ['stop_app', 'backup'],
  verify: ['backup_verify'],
  restart: ['start_app'],
  health: ['health', 'cleanup'],
}

/** An interrupted run the restarted updater deliberately left alone: nothing was rolled back, Klarix runs as it is set up now. */
export const isRecoverySkipped = (run: UpdateRun | null | undefined): boolean =>
  run?.state === 'interrupted' && run.error?.code === 'updater.recovery_skipped'

export const isRollbackStep = (id: UpdateStepId | undefined): boolean => !!id && id.startsWith('rollback_')

/** The window step a server step belongs to; null for the rollback steps. */
export function uiStepOf(id: UpdateStepId | undefined): UiStepId | null {
  if (!id) return null
  return UI_STEP_IDS.find((g) => GROUPS[g].includes(id)) ?? null
}

const byId = (run: UpdateRun, id: UpdateStepId): UpdateRunStep | undefined => run.steps?.find((s) => s.id === id)

function spanMs(s: UpdateRunStep | undefined): number | undefined {
  if (!s?.startedAt || !s.endedAt) return undefined
  const ms = Date.parse(s.endedAt) - Date.parse(s.startedAt)
  return Number.isFinite(ms) && ms >= 0 ? ms : undefined
}

export interface BuildOptions {
  /** The app is down or unreachable during an active run, so the last known server step is stale. */
  offline?: boolean
}

export function buildUiSteps(runIn: UpdateRun | null | undefined, opts: BuildOptions = {}): UiStep[] {
  if (!runIn) return UI_STEP_IDS.map((id) => ({ id, state: 'wait' }))
  // The app only goes down once the image is pulled and the backup is made and verified, so a lost connection means "restarting" at the
  // earliest. A later or rollback step known from the server is followed as it is.
  const startIdx = FORWARD.indexOf('start_app')
  const knownIdx = runIn.step ? FORWARD.indexOf(runIn.step) : -1
  const isActive = runIn.state === 'running' || runIn.state === 'queued'
  const run: UpdateRun =
    opts.offline && isActive && !isRollbackStep(runIn.step) && knownIdx < startIdx ? { ...runIn, state: 'running', step: 'start_app' } : runIn
  const currentIdx = run.step && !isRollbackStep(run.step) ? FORWARD.indexOf(run.step) : -1
  const active = run.state === 'running' || run.state === 'queued'
  const skipped = isRecoverySkipped(run)

  return UI_STEP_IDS.map((id): UiStep => {
    if (run.state === 'succeeded') {
      const total = GROUPS[id].map((m) => spanMs(byId(run, m)))
      const known = total.filter((x): x is number => x !== undefined)
      return { id, state: 'done', durationMs: known.length === total.length ? known.reduce((a, b) => a + b, 0) : undefined }
    }
    const members = GROUPS[id]
    const states = members.map((m) => byId(run, m)?.state)
    if (states.includes('failed')) return { id, state: 'fail' }
    const memberIdx = members.map((m) => FORWARD.indexOf(m))
    const allDone = states.every((s, i) => s === 'done' || s === 'skipped' || (currentIdx >= 0 && memberIdx[i] < currentIdx))
    if (allDone) {
      const spans = members.map((m) => spanMs(byId(run, m)))
      const known = spans.filter((x): x is number => x !== undefined)
      return { id, state: 'done', durationMs: known.length === spans.length ? known.reduce((a, b) => a + b, 0) : undefined }
    }
    // A step left running by an interrupted run is not running any more: it shows as aborted, like a failed one (no spinner)
    if (skipped && states.includes('running')) return { id, state: 'fail' }
    const running = states.includes('running') || (active && run.step !== undefined && members.includes(run.step))
    return { id, state: running ? 'run' : 'wait' }
  })
}

/** Index (1-based) of the step that is running now; 0 when none (queued). Used for "Schritt 2 von 5". */
export function currentUiStepNumber(steps: UiStep[]): number {
  const i = steps.findIndex((s) => s.state === 'run')
  if (i >= 0) return i + 1
  const w = steps.findIndex((s) => s.state === 'wait')
  return w > 0 ? w : w === 0 ? 0 : steps.length
}

/** The rows of a rollback; empty while nothing went wrong. */
export function buildRollbackRows(run: UpdateRun | null | undefined): RollbackRow[] {
  // Nothing was reset when the updater skipped the recovery, so there is nothing to list
  if (!run || isRecoverySkipped(run)) return []
  const rollbackSteps = (run.steps ?? []).filter((s) => isRollbackStep(s.id))
  const rolledBack = run.state === 'rolled_back' || run.state === 'interrupted'
  if (!rolledBack && run.state !== 'rollback_failed' && rollbackSteps.length === 0 && !isRollbackStep(run.step)) return []

  const stateOf = (ids: UpdateStepId[]): RollbackRowState => {
    const ss = ids.map((id) => byId(run, id)?.state)
    if (ss.includes('failed')) return 'fail'
    if (ss.every((s) => s === 'done' || s === 'skipped')) return 'done'
    if (ss.includes('running') || (run.step !== undefined && ids.includes(run.step))) return 'run'
    return rolledBack ? 'done' : 'wait'
  }
  if (rolledBack && rollbackSteps.length === 0) return [{ id: 'database', state: 'done' }, { id: 'image', state: 'done' }]
  const database = stateOf(['rollback_database'])
  const image = stateOf(['rollback_image', 'rollback_health'])
  return [
    { id: 'database', state: database },
    { id: 'image', state: image },
  ]
}

/** "1:42" for a duration, "12 s" under a minute (only used for display of finished steps). */
export function formatDuration(ms: number): string {
  const s = Math.max(0, Math.round(ms / 1000))
  if (s < 60) return `${s} s`
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`
}

/** "mm:ss" for the counter of the reconnect phase. */
export function formatClock(totalSeconds: number): string {
  const s = Math.max(0, Math.floor(totalSeconds))
  return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`
}
