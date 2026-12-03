import { useTranslation } from 'react-i18next'
import { Check, LoaderCircle, RotateCcw, X } from 'lucide-react'
import type { UpdateRun } from '../../api/updates'
import { buildRollbackRows, buildUiSteps, currentUiStepNumber, formatDuration, isRollbackStep, UI_STEP_IDS, uiStepOf, type RollbackRowState, type UiStepState } from './runSteps'
import { formatClock } from './runSteps'
import type { UpdateStatus } from '../../api/updates'
import { updateTexts } from './updateTexts'
import type { UpdateUi } from './updateState'

interface Props {
  ui: UpdateUi
  /** Run to show; defaults to the run behind the state. */
  run?: UpdateRun | null
  /** The restart counter and the "not reachable for 15 minutes" hint (restart phase). */
  restartSeconds?: number
  unreachable?: boolean
  /** Windows program: the status the package texts read (size, version). */
  status?: UpdateStatus | null
  /** Hide the progress bar and the reconnect box (a finished run only lists its steps). */
  stepsOnly?: boolean
}

type RowState = UiStepState | RollbackRowState | 'back'

function StepIcon({ state }: { state: RowState }) {
  if (state === 'done') return <Check size={14} strokeWidth={3} aria-hidden />
  if (state === 'run') return <LoaderCircle size={18} className="cl-spin" aria-hidden />
  if (state === 'fail') return <X size={14} strokeWidth={3} aria-hidden />
  if (state === 'back') return <RotateCcw size={14} strokeWidth={2.5} aria-hidden />
  return null
}

/**
 * The progress of a running update: step line with percent and bar (or the reconnect notice while the app restarts), and the five steps
 * of the plan in order (image pulled while Klarix still runs, from the backup on it is not reachable) with the two rows of a rollback below.
 */
export default function UpdateProgress({ ui, run: runProp, status = null, restartSeconds = 0, unreachable = false, stepsOnly = false }: Props) {
  const { t } = useTranslation('dialogs')
  // The program's package has no steps: one bar with the words of the slot (download with percent, then the checksum)
  if (ui.state === 'downloading' || ui.state === 'verifying') {
    const text = updateTexts(ui, status, t)
    const pct = ui.progress ?? 0
    return (
      <div className="cl-update-prog" data-package={ui.state}>
        <div className="cl-update-prog-row">
          <strong role="status">{text.status}</strong>
          <span>{pct} %</span>
        </div>
        <div className="cl-update-bar cl-update-bar--lg" role="progressbar" aria-label={t('updates.progress')} aria-valuemin={0} aria-valuemax={100} aria-valuenow={pct}>
          <i style={{ width: `${pct}%` }} />
        </div>
        {text.detail && <p className="cl-update-note">{text.detail}</p>}
      </div>
    )
  }
  const run = runProp ?? ui.run
  const steps = buildUiSteps(run, { offline: ui.state === 'restarting' })
  const rows = buildRollbackRows(run)
  const n = currentUiStepNumber(steps)
  const stepId = run?.step && !isRollbackStep(run.step) ? uiStepOf(run.step) : null
  const rollingBack = !!run?.step && isRollbackStep(run.step) && (run.state === 'running' || run.state === 'queued')

  const headline = rollingBack
    ? t('updates.status.rollingBack')
    : run?.state === 'queued' || n === 0
      ? t('updates.status.queued')
      : t('updates.progressStep', { index: n, count: UI_STEP_IDS.length, step: t(`updates.step.${stepId ?? steps[n - 1]?.id ?? 'pull'}`) })

  const stepDetail = (state: RowState, ms?: number) =>
    state === 'done' ? (ms !== undefined ? formatDuration(ms) : t('updates.stepDone')) : state === 'run' ? t('updates.stepRunning') : state === 'fail' ? t('updates.stepFailed') : state === 'back' ? t('updates.stepRestored') : ''

  return (
    <>
      {!stepsOnly && ui.state === 'restarting' && (
        <div className="cl-update-reconnect" role="status" data-state={unreachable ? 'unreachable' : 'reconnecting'}>
          <LoaderCircle size={20} className="cl-spin" aria-hidden />
          <div>
            <strong>{unreachable ? t('updates.status.unreachable') : t('updates.reconnect.title')}</strong>
            <br />
            {unreachable ? t('updates.detail.unreachable') : t('updates.detail.reconnect', { elapsed: formatClock(restartSeconds) })}
          </div>
        </div>
      )}
      {!stepsOnly && ui.state === 'installing' && (
        <div className="cl-update-prog">
          <div className="cl-update-prog-row">
            <strong>{headline}</strong>
            <span>{ui.progress ?? 0} %</span>
          </div>
          <div className="cl-update-bar cl-update-bar--lg" role="progressbar" aria-label={t('updates.progress')} aria-valuemin={0} aria-valuemax={100} aria-valuenow={ui.progress ?? 0}>
            <i style={{ width: `${ui.progress ?? 0}%` }} />
          </div>
        </div>
      )}
      <ol className="cl-update-steps" aria-label={t('updates.stepsLabel')}>
        {steps.map((s) => (
          <li key={s.id} className="cl-update-step" data-step={s.id} data-s={s.state}>
            <span className="cl-update-step-i"><StepIcon state={s.state} /></span>
            <span className="cl-update-step-n">{t(`updates.step.${s.id}`)}</span>
            <span className="cl-update-step-d">{stepDetail(s.state, s.durationMs)}</span>
          </li>
        ))}
        {rows.map((r) => {
          const state: RowState = r.state === 'done' ? 'back' : r.state
          return (
            <li key={r.id} className="cl-update-step" data-step={`rollback-${r.id}`} data-s={state}>
              <span className="cl-update-step-i"><StepIcon state={state} /></span>
              <span className="cl-update-step-n">{t(`updates.rollback.${r.id}`)}</span>
              <span className="cl-update-step-d">{stepDetail(state)}</span>
            </li>
          )
        })}
      </ol>
    </>
  )
}
