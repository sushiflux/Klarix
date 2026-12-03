import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { ArrowRight, CircleCheck, ExternalLink, Power, RotateCcw, Sparkles } from 'lucide-react'
import { extractApiError, type ApiError } from '../../api/errors'
import { getUpdateRunLog, type UpdateStatus } from '../../api/updates'
import DialogShell from '../dialogs/DialogShell'
import { useConfirm } from '../dialogs/useConfirm'
import { isStepUpCancelled, useStepUp } from '../dialogs/useStepUp'
import ErrorNotice from '../feedback/ErrorNotice'
import CopyButton from '../feedback/CopyButton'
import LoadingButton from '../controls/LoadingButton'
import { ChannelBadge } from '../brand/VersionLabel'
import { renderMarkdownLite } from '../whatsnew/richText'
import { openWhatsNew } from '../whatsnew/openWhatsNew'
import { formatDate } from '../../i18n/format'
import { fmtBytes } from '../../pages/admin/serverDb'
import type { Channel } from '../../api/version'
import { AllChangesDialog, ChangeAreas } from './UpdateChanges'
import UpdateProgress from './UpdateProgress'
import { useUpdate } from './updateContext'
import { formatDuration } from './runSteps'
import { useDesktopActions } from './useDesktopActions'
import type { UpdateErrorInfo, UpdateUiState } from './updateState'

const SYMBOL: Record<string, string> = { nightly: 'α', beta: 'β', dev: '</>' }
const badge = (channel?: string): ReactNode => (channel && channel !== 'release' ? <ChannelBadge channel={channel as Channel} symbol={SYMBOL[channel]} /> : null)

interface Props {
  open: boolean
  onClose: () => void
}

/** Installed against new version, each with its channel badge. */
function VersionStrip({ from, to, fromChannel, toChannel, published }: { from: string; to: string; fromChannel?: string; toChannel?: string; published?: string }) {
  const { t } = useTranslation('dialogs')
  return (
    <div className="cl-update-vs">
      <div className="cl-update-vs-b" data-side="installed">
        <span className="cl-update-vs-l">{t('updates.window.installed')}</span>
        <span className="cl-update-vs-v">{from}</span>
        {badge(fromChannel)}
      </div>
      <span className="cl-update-vs-arrow" aria-hidden="true"><ArrowRight size={18} /></span>
      <div className="cl-update-vs-b cl-update-vs-b--new" data-side="new">
        <span className="cl-update-vs-l">{t('updates.window.new')}</span>
        <span className="cl-update-vs-v">{to}</span>
        {badge(toChannel)}
        {published && <span className="cl-update-vs-meta">{t('updates.window.released', { date: formatDate(published) })}</span>}
      </div>
    </div>
  )
}

/** The updater's exchange folder is not readable (different PUID/PGID): the full hint, the command as copyable code. */
function AccessDeniedHint() {
  const { t } = useTranslation('dialogs')
  const command = 'docker compose up -d'
  return (
    <div className="cl-update-hint" data-hint="updater-access-denied" role="note">
      <p>{t('updates.manual.accessDenied')}</p>
      <div className="cl-update-command"><code>{command}</code><CopyButton text={command} /></div>
    </div>
  )
}

/** The steps of an install by hand, per platform (the existing selection of updateSteps.ts). */
function ManualSteps({ status, kind, imageRef, command }: { status: UpdateStatus | null; kind: string; imageRef?: string; command?: string }) {
  const { t } = useTranslation('dialogs')
  const updater = status?.install?.updater
  return (
    <div className="cl-update-manual" data-kind={kind}>
      <h3 className="cl-update-sub-h">{t('updates.manual.title')}</h3>
      {kind === 'unraid' && (
        <>
          <p>{t('updates.manual.unraid')}</p>
          {imageRef && (<><p>{t('updates.manual.imageUnraid')}</p><div className="cl-update-command"><code>{imageRef}</code><CopyButton text={imageRef} /></div></>)}
        </>
      )}
      {kind === 'docker' && command && (
        <>
          <p>{t('updates.manual.docker')}</p>
          <div className="cl-update-command"><code>{command}</code><CopyButton text={command} /></div>
          {imageRef && (<><p>{t('updates.manual.imageDocker')}</p><div className="cl-update-command"><code>{`image: ${imageRef}`}</code><CopyButton text={`image: ${imageRef}`} /></div></>)}
          {updater?.problem === 'access_denied' && <AccessDeniedHint />}
          {!updater?.present && updater?.problem !== 'access_denied' && (
            <div data-hint="updater-log-hint">
              <p>{t('updates.manual.updaterHint')}</p>
              <div className="cl-update-command"><code>docker compose logs updater</code><CopyButton text="docker compose logs updater" /></div>
            </div>
          )}
          {updater?.present && !updater.protocolOk && <p className="cl-update-hint">{t('updates.manual.updaterOutdated')}</p>}
          {updater?.present && updater.protocolOk && !updater.ready && (
            <p className="cl-update-hint">{t('updates.manual.updaterNotReady', { code: updater.notReadyCode ?? '' })}</p>
          )}
        </>
      )}
      {kind === 'generic' && <p>{t('updates.manual.generic')}</p>}
    </div>
  )
}

const FAILED_STATES: UpdateUiState[] = ['not-installed', 'rolled-back', 'recovery-skipped', 'rollback-failed']

/**
 * The update window. It opens only from the update slot (`?dialog=update` in the URL keeps it over F5) and follows the state: the offer
 * with what is new and "Aktualisieren", the progress of a run and the reconnect after the restart, the result, or a failure with the
 * complete copyable message. "Aktualisieren" asks first (own dialog), then for the step-up, then starts the run.
 */
export default function UpdateWindow({ open, onClose }: Props) {
  const { t } = useTranslation('dialogs')
  const confirm = useConfirm()
  const stepUp = useStepUp()
  const { ui, status, restartSeconds, unreachable, demo, check, install, desktop } = useUpdate()
  const { restartNow, unschedule, retryDownload } = useDesktopActions()
  const [installError, setInstallError] = useState<unknown>(null)
  const [submitting, setSubmitting] = useState(false)
  const [allOpen, setAllOpen] = useState(false)
  const [log, setLog] = useState<{ runId: string; text: string | null } | null>(null)
  const logRequested = useRef<string | null>(null)
  const run = ui.run

  // The complete log of a failed run joins the copied text (the exact manual steps of a failed rollback are in it)
  const wantLog = open && !demo && FAILED_STATES.includes(ui.state) && run?.runId
  useEffect(() => {
    if (!wantLog || logRequested.current === run?.runId) return
    const id = run!.runId
    logRequested.current = id
    let alive = true
    getUpdateRunLog(id).then((text) => { if (alive) setLog({ runId: id, text }) }).catch(() => { if (alive) setLog({ runId: id, text: null }) })
    return () => { alive = false }
  }, [wantLog, run])

  const target = status?.latest?.version

  const startInstall = async (runningWorkConfirmed: boolean) => {
    if (!target || submitting) return
    setInstallError(null)
    if (!runningWorkConfirmed) {
      const ok = await confirm({
        title: t('updates.confirm.title'),
        message: (
          <>
            <p>{t('updates.confirm.text', { version: target })}</p>
            <p>{t('updates.confirm.rollback')}</p>
          </>
        ),
        confirmLabel: t('updates.confirm.action'),
      })
      if (!ok) return
    }
    setSubmitting(true)
    try {
      const request = { targetVersion: target, confirmRunningWork: runningWorkConfirmed || undefined }
      // The demo switch has no server and no step-up
      if (demo) await install(request)
      else await stepUp.run(() => install(request))
    } catch (e) {
      if (isStepUpCancelled(e)) return
      const err = extractApiError(e)
      if (err.code === 'update.running_work' && !runningWorkConfirmed) {
        setSubmitting(false)
        const ok = await confirm({ title: t('updates.runningWork.title'), message: err.message, confirmLabel: t('updates.runningWork.action'), tone: 'danger' })
        if (ok) await startInstall(true)
        return
      }
      // The offer is gone or changed: look again, the window then shows what is on offer now
      if (err.code === 'update.not_available' || err.code === 'update.target_mismatch') void check()
      setInstallError(err)
    } finally {
      setSubmitting(false)
    }
  }

  // The window stays (the URL keeps it): it flips to the offer once the new check has answered, or closes when nothing is on offer any more
  const retry = () => void check()

  const busy = desktop.busy !== null || desktop.closing

  // ── Failed states: the complete message in the shared notice ─────────────────
  const failure = useMemo((): { title: string; error: ApiError } | null => {
    const e: UpdateErrorInfo | null = ui.error
    if (!e) return null
    const lines: string[] = []
    if (e.details) lines.push(e.details)
    if (run && e.source === 'run') {
      const facts = [
        `${t('updates.facts.from')}: ${run.fromVersion}`,
        `${t('updates.facts.to')}: ${run.targetVersion}`,
        run.step ? `${t('updates.facts.step')}: ${run.step}${run.stepIndex && run.stepCount ? ` (${run.stepIndex}/${run.stepCount})` : ''}` : '',
        run.backupFile ? `${t('updates.facts.backup')}: ${run.backupFile}` : '',
        run.migrationsRan !== undefined ? `${t('updates.facts.migrations')}: ${run.migrationsRan ? t('updates.yes') : t('updates.no')}` : '',
        run.databaseRestored !== undefined ? `${t('updates.facts.databaseRestored')}: ${run.databaseRestored ? t('updates.yes') : t('updates.no')}` : '',
      ].filter(Boolean)
      lines.push('', ...facts)
      if (log && log.runId === run.runId) lines.push('', `--- ${t('updates.facts.log')} ---`, log.text ?? t('updates.facts.logUnavailable'))
    }
    const title =
      ui.state === 'check-failed' ? t('updates.error.checkFailed')
      : ui.state === 'download-failed' ? t('updates.error.downloadFailed', { version: ui.version ?? '' })
      : ui.state === 'not-installed' ? t('updates.error.notInstalled', { version: run?.targetVersion ?? '' })
      : ui.state === 'rolled-back' ? t('updates.error.rolledBack', { version: run?.targetVersion ?? '', old: run?.fromVersion ?? '' })
      : ui.state === 'recovery-skipped' ? t('updates.error.recoverySkipped', { version: run?.targetVersion ?? '' })
      : t('updates.error.rollbackFailed')
    return { title, error: { code: e.code, message: e.message, errorId: e.errorId, details: lines.join('\n').trim() || undefined } }
  }, [ui.error, ui.state, ui.version, run, log, t])

  const channelNew = status?.latest?.channel
  const channelOld = status?.currentChannel

  // ── Content per state ────────────────────────────────────────────────────────
  let title = t('updates.window.title.available')
  let body: ReactNode = null
  let footer: ReactNode = <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('close')}</button>

  const whatsNew = (s: UpdateStatus | null) => {
    const entry = s?.latest?.entries?.[0]
    return (
      <>
        <div>
          <h3 className="cl-update-sub-h">{t('updates.window.whatsNew')}</h3>
          {entry ? <ChangeAreas entry={entry} /> : s?.latest?.notes ? <div className="cl-update-notes cl-scroll">{renderMarkdownLite(s.latest.notes)}</div> : <p className="cl-dialog-text">{t('whatsNew.empty')}</p>}
        </div>
        <button type="button" className="cl-update-link" onClick={() => setAllOpen(true)} data-act="all-changes">
          <ExternalLink size={16} aria-hidden /> {t('updates.window.allChanges')}
        </button>
      </>
    )
  }

  switch (ui.state) {
    case 'available':
    case 'available-manual': {
      title = t('updates.window.title.available')
      body = (
        <>
          <VersionStrip from={status?.currentVersion ?? ''} to={status?.latest?.version ?? ''} fromChannel={channelOld} toChannel={channelNew} published={status?.latest?.publishedAt} />
          {whatsNew(status)}
          {ui.state === 'available-manual' && (
            <ManualSteps status={status} kind={ui.steps.kind} imageRef={'imageRef' in ui.steps ? ui.steps.imageRef : undefined} command={ui.steps.kind === 'docker' ? ui.steps.command : undefined} />
          )}
        </>
      )
      if (ui.state === 'available') {
        footer = (
          <>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('updates.window.later')}</button>
            <LoadingButton className="cl-btn cl-btn-primary" loading={submitting} onClick={() => void startInstall(false)} data-act="install">{t('updates.window.update')}</LoadingButton>
          </>
        )
      }
      break
    }
    case 'available-desktop':
    case 'downloading':
    case 'verifying':
    case 'ready':
    case 'scheduled': {
      title = t(`updates.window.title.${ui.state}`)
      const total = ui.desktop?.bytesTotal
      const newer = ui.desktop?.newerFailed
      const packaged = ui.state === 'ready' || ui.state === 'scheduled'
      body = (
        <>
          <VersionStrip from={status?.currentVersion ?? ''} to={ui.desktop?.version ?? status?.latest?.version ?? ''} fromChannel={channelOld} toChannel={ui.desktop?.channel ?? channelNew} published={status?.latest?.publishedAt} />
          {(ui.state === 'downloading' || ui.state === 'verifying') && <UpdateProgress ui={ui} status={status} />}
          {packaged && (
            <>
              <p className="cl-update-note" data-hint="desktop-package">{t(ui.state === 'ready' ? 'updates.window.desktopReady' : 'updates.window.desktopScheduled')}</p>
              <dl className="cl-update-facts">
                {total ? (<><dt>{t('updates.window.desktopSize')}</dt><dd>{fmtBytes(total)}</dd></>) : null}
                <dt>SHA-256</dt><dd>{t('updates.window.desktopVerified')}</dd>
              </dl>
            </>
          )}
          {newer?.error && <ErrorNotice error={newer.error} title={t('updates.error.newerFailed', { version: newer.display ?? newer.version })} />}
          {ui.state === 'available-desktop' && <p className="cl-update-note">{t('updates.window.desktopBackground')}</p>}
          {whatsNew(status)}
        </>
      )
      if (ui.state === 'ready') {
        footer = (
          <>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('updates.window.later')}</button>
            <LoadingButton className="cl-btn cl-btn-ghost" loading={desktop.busy === 'schedule'} disabled={busy} onClick={() => void desktop.setApplyOnExit(true)} data-act="install-on-exit">
              <Power size={16} aria-hidden /> {t('updates.window.installOnExit')}
            </LoadingButton>
            <LoadingButton className="cl-btn cl-btn-primary" loading={desktop.busy === 'restart'} disabled={busy} onClick={() => void restartNow()} data-act="restart">{t('updates.window.restartNow')}</LoadingButton>
          </>
        )
      } else if (ui.state === 'scheduled') {
        footer = (
          <>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('close')}</button>
            <LoadingButton className="cl-btn cl-btn-ghost" loading={desktop.busy === 'restart'} disabled={busy} onClick={() => void restartNow()} data-act="restart">{t('updates.window.restartNow')}</LoadingButton>
            <LoadingButton className="cl-btn cl-btn-primary" loading={desktop.busy === 'schedule'} disabled={busy} onClick={() => void unschedule()} data-act="unschedule">{t('updates.window.unschedule')}</LoadingButton>
          </>
        )
      }
      break
    }
    case 'download-failed': {
      title = t('updates.window.title.download-failed')
      body = (
        <>
          <VersionStrip from={status?.currentVersion ?? ''} to={ui.desktop?.version ?? status?.latest?.version ?? ''} fromChannel={channelOld} toChannel={ui.desktop?.channel ?? channelNew} />
          {failure && <ErrorNotice error={failure.error} title={failure.title} />}
        </>
      )
      footer = (
        <>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('close')}</button>
          <LoadingButton className="cl-btn cl-btn-primary" loading={desktop.busy === 'retry'} disabled={busy} onClick={() => void retryDownload()} data-act="retry-download">
            <RotateCcw size={16} aria-hidden /> {t('updates.window.retry')}
          </LoadingButton>
        </>
      )
      break
    }
    case 'installing':
    case 'restarting': {
      title = ui.state === 'restarting' ? t('updates.window.title.restarting') : t('updates.window.title.installing')
      const who = run?.requestedBy?.userName
      body = (
        <>
          <VersionStrip from={run?.fromVersion ?? ''} to={run?.targetVersion ?? ''} fromChannel={channelOld} toChannel={channelNew} />
          <UpdateProgress ui={ui} restartSeconds={restartSeconds} unreachable={unreachable} />
          <p className="cl-update-note">{who ? t('updates.window.canClose', { name: who }) : t('updates.window.canCloseAnonymous')}</p>
        </>
      )
      break
    }
    case 'succeeded': {
      title = t('updates.window.title.succeeded')
      const took = run?.startedAt && run.finishedAt ? Date.parse(run.finishedAt) - Date.parse(run.startedAt) : NaN
      body = (
        <>
          <div className="cl-update-ok">
            <span className="cl-update-ok-ico" aria-hidden="true"><CircleCheck size={24} /></span>
            <div>
              <div className="cl-update-ok-t">{t('updates.window.nowOn', { version: run?.targetVersion ?? '' })}</div>
              {badge(channelOld)}
            </div>
          </div>
          <UpdateProgress ui={ui} stepsOnly />
          <dl className="cl-update-facts">
            {Number.isFinite(took) && took >= 0 && (<><dt>{t('updates.facts.duration')}</dt><dd>{formatDuration(took)}</dd></>)}
            {run?.backupFile && (<><dt>{t('updates.facts.backup')}</dt><dd>{run.backupFile}</dd></>)}
            {run?.migrationsRan !== undefined && (<><dt>{t('updates.facts.migrations')}</dt><dd>{run.migrationsRan ? t('updates.facts.migrationsRan') : t('updates.facts.migrationsNone')}</dd></>)}
          </dl>
        </>
      )
      footer = (
        <>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('close')}</button>
          <button type="button" className="cl-btn cl-btn-primary" onClick={() => openWhatsNew()}><Sparkles size={16} aria-hidden /> {t('updates.showWhatsNew')}</button>
        </>
      )
      break
    }
    case 'check-failed':
    case 'not-installed':
    case 'rolled-back':
    case 'recovery-skipped':
    case 'rollback-failed': {
      title = t(`updates.window.title.${ui.state}`)
      body = (
        <>
          {failure && <ErrorNotice error={failure.error} title={failure.title} />}
          {(ui.state === 'rolled-back' || ui.state === 'recovery-skipped' || ui.state === 'rollback-failed') && <UpdateProgress ui={ui} stepsOnly />}
        </>
      )
      footer =
        ui.state === 'rollback-failed' ? (
          <button type="button" className="cl-btn cl-btn-primary" onClick={onClose}>{t('close')}</button>
        ) : (
          <>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('close')}</button>
            <button type="button" className="cl-btn cl-btn-primary" onClick={retry} data-act="retry"><RotateCcw size={16} aria-hidden /> {t('updates.window.retry')}</button>
          </>
        )
      break
    }
    default:
      break
  }

  return (
    <>
      <DialogShell
        open={open && ui.hasWindow}
        onClose={onClose}
        size="md"
        className="cl-update-window"
        // The main action of the footer, not the first link of the body (no stray focus ring on a link)
        initialFocus={() => document.querySelector<HTMLElement>('.cl-update-window .cl-dialog-footer > :last-child')}
        title={title}
        footer={footer}
      >
        <div className="cl-update-window-body" data-state={ui.state}>
          {body}
          {desktop.error && (
            <ErrorNotice error={desktop.error.error} title={t(`updates.error.${desktop.error.kind === 'restart' ? 'restartFailed' : desktop.error.kind === 'schedule' ? 'scheduleFailed' : 'retryFailed'}`)} />
          )}
          {installError !== null && (ui.state === 'available' || ui.state === 'available-manual') && <ErrorNotice error={installError} title={t('updates.error.installFailed')} />}
        </div>
      </DialogShell>
      <AllChangesDialog open={allOpen} onClose={() => setAllOpen(false)} />
    </>
  )
}
