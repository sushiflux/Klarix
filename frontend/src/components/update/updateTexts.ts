import type { TFunction } from 'i18next'
import type { UpdateStatus } from '../../api/updates'
import { formatDate, formatDateTime } from '../../i18n/format'
import { buildUiSteps, currentUiStepNumber, isRollbackStep, UI_STEP_IDS, uiStepOf } from './runSteps'
import type { UpdateUi } from './updateState'

// The texts of the info icon and the update slot for one UI state. Pure functions of the state, the status and the
// translation function of namespace "dialogs"; the tooltip and the aria-label are the same string (the state is never colour alone).

export interface TextContext {
  /** Seconds since the app went away (restart phase). */
  restartSeconds?: number
  /** The app has not come back for a long time (15 minutes). */
  unreachable?: boolean
}

export interface UpdateTexts {
  tooltip: string
  /** The tooltip without the leading "Info · ": for a menu button that says "Menü öffnen · Update verfügbar"; empty when plain. */
  hint: string
  status: string
  detail: string
  main: string
  checkReason: string
}

/** "heute, 14:05" for today, else the short date and time. */
export function formatWhen(iso: string | undefined, t: TFunction): string {
  if (!iso) return ''
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return ''
  const now = new Date()
  const sameDay = d.getFullYear() === now.getFullYear() && d.getMonth() === now.getMonth() && d.getDate() === now.getDate()
  return sameDay ? t('updates.today', { time: formatDate(d, { timeStyle: 'short' }) }) : formatDateTime(d)
}

/** The first sentence of a message (the slot shows it; the complete text is in the details). Never cut inside a sentence. */
const firstSentence = (text: string): string => /^[\s\S]+?[.!?](?=\s|$)/.exec(text.trim())?.[0] ?? text.trim()

const mm = (seconds: number) => `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`

export function tooltipText(ui: Pick<UpdateUi, 'tooltip' | 'progress'>, t: TFunction): string {
  return t(`updates.tooltip.${ui.tooltip}`, { percent: ui.progress ?? 0 })
}

const MB = 1024 * 1024
/** "30 von 71 MB" while the size is known, else empty. */
const loaded = (percent: number, total: number | null | undefined): { done: number; total: number } | null =>
  total && total > 0 ? { done: Math.round((total * percent) / 100 / MB), total: Math.round(total / MB) } : null

export function updateTexts(ui: UpdateUi, status: UpdateStatus | null, t: TFunction, ctx: TextContext = {}): UpdateTexts {
  const tooltip = tooltipText(ui, t)
  const hint = ui.tooltip === 'info' ? '' : tooltip.replace(/^Info · /, '')
  const run = ui.run
  const code = ui.error?.code ?? ''
  const checked = formatWhen(status?.checkedAt, t)
  const channel = status?.checkChannel ? t(`updates.channel.${status.checkChannel}`, { defaultValue: status.checkChannel }) : ''
  const version = ui.version ?? ''
  const base = { tooltip, hint, main: ui.main ? t(`updates.main.${ui.main}`) : '', checkReason: ui.checkDisabledReason ? t(`updates.checkReason.${ui.checkDisabledReason}`) : '' }

  switch (ui.state) {
    case 'hidden':
      return { ...base, status: '', detail: '' }
    case 'loading': // only says that the status is being loaded; no claim about the update itself
      return { ...base, status: t('updates.status.loading'), detail: '' }
    case 'unknown':
      return { ...base, status: t('updates.status.unknown'), detail: t('updates.detail.unknown', { frequency: t(`updates.frequencyDetail.${status?.checkFrequency ?? 'start'}`) }) }
    case 'dev':
      return { ...base, status: t('updates.status.dev'), detail: '' }
    case 'checking':
      return { ...base, status: t('updates.status.checking'), detail: checked ? t('updates.detail.lastChecked', { when: checked }) : '' }
    case 'up-to-date':
      return { ...base, status: t('updates.status.upToDate'), detail: [checked ? t('updates.detail.lastChecked', { when: checked }) : '', channel ? t('updates.detail.channel', { channel }) : ''].filter(Boolean).join(' · ') }
    case 'available':
      return {
        ...base,
        status: t('updates.status.available', { version }),
        detail: [status?.latest?.publishedAt ? t('updates.detail.published', { date: formatDate(status.latest.publishedAt) }) : '', t('updates.detail.oneClick')].filter(Boolean).join(' · '),
      }
    case 'available-manual':
      return {
        ...base,
        status: t('updates.status.available', { version }),
        detail: [status?.latest?.publishedAt ? t('updates.detail.published', { date: formatDate(status.latest.publishedAt) }) : '', t(`updates.detail.manual.${ui.steps.kind}`)].filter(Boolean).join(' · '),
      }
    case 'installing': {
      const steps = buildUiSteps(run)
      const n = currentUiStepNumber(steps)
      const who = run?.requestedBy?.userName
      const started = formatWhen(run?.startedAt, t)
      let statusLine: string
      if (run?.step && isRollbackStep(run.step)) statusLine = t('updates.status.rollingBack')
      else if (run?.state === 'queued' || n === 0) statusLine = t('updates.status.queued')
      else {
        const id = uiStepOf(run?.step) ?? steps[n - 1]?.id ?? UI_STEP_IDS[0]
        statusLine = t('updates.status.installing', { index: n, count: UI_STEP_IDS.length, step: t(`updates.step.${id}`) })
      }
      const detail = started
        ? t(who ? 'updates.detail.startedBy' : 'updates.detail.started', { time: started, name: who }) + ' · ' + t('updates.detail.unreachableSoon')
        : t('updates.detail.unreachableSoon')
      return { ...base, status: statusLine, detail }
    }
    case 'restarting':
      if (ctx.unreachable) return { ...base, status: t('updates.status.unreachable'), detail: t('updates.detail.unreachable') }
      return { ...base, status: t('updates.status.restarting'), detail: t('updates.detail.reconnect', { elapsed: mm(ctx.restartSeconds ?? 0) }) }
    case 'succeeded':
      return {
        ...base,
        status: t('updates.status.succeeded', { version }),
        detail: [formatWhen(run?.finishedAt, t), run?.backupFile ? t('updates.detail.backup', { file: run.backupFile }) : ''].filter(Boolean).join(' · '),
      }
    case 'check-failed':
      return { ...base, status: t('updates.status.checkFailed', { code }), detail: firstSentence(ui.error?.message ?? '') }
    case 'not-installed':
      return { ...base, status: t('updates.status.notInstalled', { code }), detail: [t('updates.detail.nothingChanged'), ui.error?.message ? firstSentence(ui.error.message) : ''].filter(Boolean).join(' ') }
    case 'rolled-back':
      return {
        ...base,
        status: t('updates.status.rolledBack', { version: run?.fromVersion ?? '' }),
        detail: [t('updates.detail.rolledBack'), code].filter(Boolean).join(' · '),
      }
    case 'recovery-skipped':
      return {
        ...base,
        status: t('updates.status.recoverySkipped'),
        detail: [t('updates.detail.recoverySkipped'), code].filter(Boolean).join(' · '),
      }
    case 'rollback-failed':
      return { ...base, status: t('updates.status.rollbackFailed'), detail: t('updates.detail.rollbackFailed') }

    // ── Windows program ──
    case 'unsupported':
      return { ...base, status: t(ui.desktop?.unsupportedReason === 'dev' ? 'updates.status.unsupportedDev' : 'updates.status.unsupportedNotInstalled'), detail: '' }
    case 'available-desktop': {
      const total = ui.desktop?.bytesTotal
      return { ...base, status: t('updates.status.available', { version }), detail: [total ? t('updates.detail.desktopSize', { size: Math.round(total / MB) }) : '', t('updates.detail.desktopBackground')].filter(Boolean).join(' ') }
    }
    case 'downloading': {
      const size = loaded(ui.progress ?? 0, ui.desktop?.bytesTotal)
      return {
        ...base,
        status: t('updates.status.downloading', { percent: ui.progress ?? 0 }),
        detail: [size ? t('updates.detail.desktopLoaded', size) : '', t('updates.detail.desktopUsable')].filter(Boolean).join(' '),
      }
    }
    case 'verifying':
      return { ...base, status: t('updates.status.verifying'), detail: t('updates.detail.desktopVerifying') }
    case 'ready':
    case 'scheduled': {
      const newer = ui.desktop?.newerFailed
      return {
        ...base,
        status: t(ui.state === 'ready' ? 'updates.status.ready' : 'updates.status.scheduled', { version }),
        detail: [t(ui.state === 'ready' ? 'updates.detail.desktopReady' : 'updates.detail.desktopScheduled'), newer ? t('updates.detail.desktopNewerFailed', { version: newer.version }) : ''].filter(Boolean).join(' '),
      }
    }
    case 'download-failed':
      return { ...base, status: t('updates.status.downloadFailed', { code }), detail: firstSentence(ui.error?.message ?? '') }
  }
}
