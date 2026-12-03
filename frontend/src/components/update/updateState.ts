import type { DesktopUpdateInfo, UpdateInstallMode, UpdateRun, UpdateRunError, UpdateStatus } from '../../api/updates'
import { isRecoverySkipped } from './runSteps'
import { selectUpdateSteps, type UpdateSteps } from './updateSteps'

// Pure mapping: what the server reports (+ what this browser knows) -> the one UI state of the info icon, the update slot and the
// update window. No React, no texts: the texts come from updateTexts.ts, the markup from the components.

export type UpdateUiState =
  | 'hidden'            // not an administrator: plain icon, no slot
  | 'loading'           // the first answer of the server is not in yet: nothing is known, nothing is claimed
  | 'unknown'           // never checked
  | 'dev'               // development build: no update check
  | 'checking'
  | 'up-to-date'
  | 'available'         // one click possible
  | 'available-manual'  // steps by hand (Compose without updater, Unraid, other)
  // ── Windows program (contract 4.3): the program loads and checks the package itself, one click installs it ──
  | 'available-desktop' // offered, the download starts by itself in the background
  | 'downloading'
  | 'verifying'         // downloaded, the SHA-256 is being checked
  | 'ready'             // loaded and checked: "Jetzt neu starten"
  | 'scheduled'         // "Beim Beenden installieren" is set
  | 'download-failed'
  | 'unsupported'       // development build or a copy that was not installed with the setup: no updates
  | 'installing'
  | 'restarting'
  | 'succeeded'
  | 'check-failed'
  | 'not-installed'     // run refused / failed, nothing changed
  | 'rolled-back'       // run failed, old version and data are back
  | 'recovery-skipped'  // run interrupted, the restarted updater changed nothing: Klarix runs as it is set up now
  | 'rollback-failed'   // run failed and the rollback failed too: the operator has to act

/** What the info icon shows at its top right. */
export type UpdateMark = 'plain' | 'dot' | 'ring-dot' | 'ring-spin-dot' | 'ring-full' | 'ring-check' | 'hollow' | 'warn'
export type UpdateTone = 'neutral' | 'ok' | 'primary' | 'warning'
export type UpdateIcon = 'question' | 'code' | 'refresh' | 'check' | 'arrow-down' | 'loader' | 'power' | 'alert' | 'shield-check'
export type UpdateTooltip =
  | 'info' | 'available' | 'installing' | 'restarting' | 'checkFailed' | 'notInstalled' | 'rolledBack' | 'recoverySkipped' | 'rollbackFailed'
  | 'downloading' | 'verifying' | 'ready' | 'scheduled' | 'downloadFailed'

export interface UpdateErrorInfo extends UpdateRunError {
  /** Where it came from: the check request/response or a run of the updater. */
  source: 'check' | 'run'
}

export interface UpdateInputs {
  /** Only administrators see a dot, a slot or a window. */
  admin: boolean
  status: UpdateStatus | null
  /** The freshest run known: the polled one, else `status.install.run`. */
  run: UpdateRun | null
  /** A check request of this browser is in flight. */
  checking: boolean
  /** A check request of this browser failed (network, rate limit ...); cleared by the next successful check. */
  requestError: { code: string; message: string; errorId?: string; details?: string } | null
  /** The run poll cannot reach the app (it restarts). Only meaningful while a run is active. */
  connectionLost: boolean
  /** The first answer (or failure) of the status request is in. Omitted = loaded; false only before the first answer. */
  loaded?: boolean
  /** Run id the administrator already looked at by a successful check; its result no longer shows. */
  ackedRunId?: string | null
}

export interface UpdateUi {
  state: UpdateUiState
  mark: UpdateMark
  tone: UpdateTone
  icon: UpdateIcon
  /** The status icon turns (spinner). */
  spin: boolean
  /** 0..100 while a run is active, else null. */
  progress: number | null
  /** The bar has no known value (restart). */
  indeterminate: boolean
  /** Which single button of the slot is filled. */
  filled: 'check' | 'main' | 'none'
  /** Label of the main action at the top right of the slot; null = none. */
  main: 'details' | 'progress' | 'restart' | 'unschedule' | 'retry' | null
  /** "Nach Updates suchen": clickable, running (spinner over the label) or disabled with a reason. */
  check: 'enabled' | 'busy' | 'disabled'
  checkDisabledReason?: 'dev' | 'installing' | 'downloading' | 'verifying' | 'notInstalled'
  tooltip: UpdateTooltip
  /** The update window can be opened (and stays open) in this state. */
  hasWindow: boolean
  /** How to install by hand (state available-manual and the manual hint of a failed one-click). */
  steps: UpdateSteps
  /** The run that explains the state (installing, restarting, result). */
  run: UpdateRun | null
  /** The complete error of a failed state. */
  error: UpdateErrorInfo | null
  /** Version on offer / being installed / installed, as the server writes it. */
  version?: string
  mode: UpdateInstallMode
  /** Windows program: the package state behind the state (texts and the update window read it). */
  desktop?: DesktopUpdateInfo
}

const ACTIVE = new Set(['queued', 'running'])
const FAILED = new Set(['refused', 'failed'])
const ROLLED_BACK = new Set(['rolled_back', 'interrupted'])

export const isRunActive = (run: UpdateRun | null | undefined): boolean => !!run && ACTIVE.has(run.state)
export const isRunFinished = (run: UpdateRun | null | undefined): boolean =>
  !!run && (run.state === 'succeeded' || FAILED.has(run.state) || ROLLED_BACK.has(run.state) || run.state === 'rollback_failed')

/** The install mode the server reports; an older backend without the field is derived from the platform. */
export function installMode(status: Pick<UpdateStatus, 'platform' | 'install'> | null): UpdateInstallMode {
  if (status?.install?.mode) return status.install.mode
  if (status?.platform === 'docker') return 'manual'
  if (status?.platform === 'windows-desktop') return 'desktop'
  if (status?.platform === 'unraid') return 'platform'
  return 'none'
}

const clampPct = (n: number | undefined): number => Math.max(0, Math.min(100, Math.round(n ?? 0)))

const BASE: Omit<UpdateUi, 'state' | 'steps' | 'mode'> = {
  mark: 'plain', tone: 'neutral', icon: 'question', spin: false, progress: null, indeterminate: false,
  filled: 'none', main: null, check: 'enabled', tooltip: 'info', hasWindow: false, run: null, error: null,
}

export function mapUpdateState(input: UpdateInputs): UpdateUi {
  const { status, run, admin } = input
  const mode = installMode(status)
  const steps: UpdateSteps = status ? selectUpdateSteps(status) : { kind: 'generic' }
  const make = (state: UpdateUiState, over: Partial<UpdateUi>): UpdateUi => ({ ...BASE, state, steps, mode, ...over })

  // Everyone else: the plain icon, nothing else.
  if (!admin) return make('hidden', {})

  // Before the first answer nothing is known: a calm placeholder (no filled button, no dot, no claim); same card, same button spot.
  if (input.loaded === false && !status && !run) {
    return make('loading', { icon: 'loader', spin: true, filled: 'none', check: 'disabled' })
  }

  // Windows program: the package states of the program come first (a download in progress, a package that is ready or set for the exit)
  // A status that is disabled as "not-installed" is the same fact as the program's own `unsupported` state, also when the `desktop` block is missing
  const desk: DesktopUpdateInfo | undefined = status?.desktop
    ?? (status?.status === 'disabled' && status.disabledReason === 'not-installed' ? { state: 'unsupported', unsupportedReason: 'not-installed' } : undefined)
  const version = desk?.version ?? status?.latest?.version
  const desktopUi = (state: UpdateUiState, over: Partial<UpdateUi>) => make(state, { hasWindow: true, version: version ?? undefined, desktop: desk, ...over })
  if (desk?.state === 'unsupported') {
    // No dot, no window, one sentence; checking is off, the reason names why
    return make('unsupported', { icon: 'code', filled: 'none', check: 'disabled', checkDisabledReason: desk.unsupportedReason === 'dev' ? 'dev' : 'notInstalled', desktop: desk })
  }
  if (desk?.state === 'downloading') {
    return desktopUi('downloading', {
      mark: 'ring-dot', tone: 'primary', icon: 'arrow-down', progress: clampPct(desk.percent ?? 0), filled: 'main', main: 'progress',
      check: 'disabled', checkDisabledReason: 'downloading', tooltip: 'downloading',
    })
  }
  if (desk?.state === 'verifying') {
    return desktopUi('verifying', {
      mark: 'ring-full', tone: 'primary', icon: 'shield-check', progress: 100, filled: 'main', main: 'progress',
      check: 'disabled', checkDisabledReason: 'verifying', tooltip: 'verifying',
    })
  }

  // 1. A run is going on: installing, or restarting while the app is down (also when this browser cannot reach it).
  if (run && isRunActive(run)) {
    const restarting = !!run.appOffline || input.connectionLost
    return restarting
      ? make('restarting', {
          mark: 'ring-spin-dot', tone: 'primary', icon: 'power', progress: null, indeterminate: true,
          filled: 'main', main: 'progress', check: 'disabled', checkDisabledReason: 'installing', tooltip: 'restarting', hasWindow: true, run, version: run.targetVersion,
        })
      : make('installing', {
          mark: 'ring-dot', tone: 'primary', icon: 'loader', spin: true, progress: clampPct(run.progress),
          filled: 'main', main: 'progress', check: 'disabled', checkDisabledReason: 'installing', tooltip: 'installing', hasWindow: true, run, version: run.targetVersion,
        })
  }

  // 2. A check is running (started here or by another window).
  const packageHeld = desk?.state === 'ready' || desk?.state === 'scheduled' // the card stays, only its check button shows the spinner
  if ((input.checking || status?.checking) && !packageHeld) {
    return make('checking', { icon: 'refresh', spin: true, filled: 'check', check: 'busy', version: status?.latest?.version })
  }

  // 3. A failed manual check. An automatic failure shows nothing (it is not an error of the user's action).
  const checkError = input.requestError ?? (status?.status === 'error' && status.error && status.errorSource !== 'automatic' ? status.error : null)
  if (checkError) {
    return make('check-failed', {
      mark: 'warn', tone: 'warning', icon: 'alert', filled: 'main', main: 'details', tooltip: 'checkFailed', hasWindow: true,
      error: { ...checkError, source: 'check' },
    })
  }

  // Windows program: a package that is ready or set for the exit stays on screen while a check runs (its button just shows the spinner);
  // a failed manual check (above) and a failed download are reported first
  if (desk?.state === 'ready' || desk?.state === 'scheduled') {
    return desktopUi(desk.state, {
      mark: desk.state === 'ready' ? 'ring-check' : 'hollow', tone: 'primary', icon: desk.state === 'ready' ? 'check' : 'power',
      filled: 'main', main: desk.state === 'ready' ? 'restart' : 'unschedule', check: input.checking || status?.checking ? 'busy' : 'enabled', tooltip: desk.state,
    })
  }
  if (desk?.state === 'failed' && desk.error) {
    return desktopUi('download-failed', {
      mark: 'warn', tone: 'warning', icon: 'alert', filled: 'main', main: 'retry', tooltip: 'downloadFailed',
      error: { ...desk.error, source: 'check' },
    })
  }

  // 4. The result of the last run, until the administrator looked at it by a successful check (or started the next run).
  if (run && isRunFinished(run) && run.runId !== input.ackedRunId) {
    const error: UpdateErrorInfo | null = run.error ? { ...run.error, source: 'run' } : null
    if (run.state === 'succeeded') {
      // Only while the installed version is the one that was installed and nothing newer is on offer
      const stillCurrent = !status || (status.currentVersion === run.targetVersion && status.status !== 'update_available')
      if (stillCurrent) {
        return make('succeeded', { tone: 'ok', icon: 'check', check: 'enabled', run, version: run.targetVersion, hasWindow: true })
      }
    } else if (FAILED.has(run.state)) {
      return make('not-installed', {
        mark: 'warn', tone: 'warning', icon: 'alert', filled: 'main', main: 'details', tooltip: 'notInstalled', hasWindow: true, run, error, version: run.targetVersion,
      })
    } else if (isRecoverySkipped(run)) {
      return make('recovery-skipped', {
        mark: 'warn', tone: 'warning', icon: 'alert', filled: 'main', main: 'details', tooltip: 'recoverySkipped', hasWindow: true, run, error, version: run.targetVersion,
      })
    } else if (ROLLED_BACK.has(run.state)) {
      return make('rolled-back', {
        mark: 'warn', tone: 'warning', icon: 'alert', filled: 'main', main: 'details', tooltip: 'rolledBack', hasWindow: true, run, error, version: run.targetVersion,
      })
    } else if (run.state === 'rollback_failed') {
      return make('rollback-failed', {
        mark: 'warn', tone: 'warning', icon: 'alert', filled: 'main', main: 'details', tooltip: 'rollbackFailed', hasWindow: true, run, error, version: run.targetVersion,
      })
    }
  }

  // 5. What the last check found.
  if (!status) return make('unknown', { icon: 'question', filled: 'check' })
  if (status.status === 'disabled' && status.disabledReason === 'dev') {
    return make('dev', { icon: 'code', filled: 'none', check: 'disabled', checkDisabledReason: 'dev' })
  }
  if (status.status === 'up_to_date') return make('up-to-date', { tone: 'ok', icon: 'check', filled: 'none' })
  if (status.status === 'update_available' && status.latest) {
    const common = { mark: 'dot', tone: 'primary', icon: 'arrow-down', filled: 'main', main: 'details', tooltip: 'available', hasWindow: true, version: status.latest.version } as const
    if (mode === 'desktop') return make('available-desktop', { ...common, main: 'progress', desktop: desk })
    return mode === 'one_click' ? make('available', common) : make('available-manual', common)
  }
  // never checked, an automatic failure, or the old "switched off" answer: nothing is known
  return make('unknown', { icon: 'question', filled: 'check' })
}

/** The state of a non-administrator: the plain icon (used before anything was loaded). */
export const HIDDEN_UI: UpdateUi = mapUpdateState({ admin: false, status: null, run: null, checking: false, requestError: null, connectionLost: false })

/** Percent for the tooltip "Info · Update wird installiert 42 %". */
export const progressOf = (ui: Pick<UpdateUi, 'progress'>): number => ui.progress ?? 0
