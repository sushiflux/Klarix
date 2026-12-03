import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  checkForUpdates, getServedVersion, getUpdateRun, getUpdateStatus, installUpdate, isConnectionLost, restartDesktopUpdate, retryDesktopDownload,
  setDesktopApplyOnExit, setUpdateRestarting,
  type UpdateInstallRequest, type UpdateRun, type UpdateStatus,
} from '../../api/updates'
import { extractApiError, type ApiError } from '../../api/errors'
import { isStepUpCancelled, useStepUp } from '../dialogs/useStepUp'
import { getRunningWork } from '../../desktop/runningWork'
import { isRunningWorkRefusal, serverWorkOnRestart, type DesktopActionError, type ApplyResult, type DesktopActionKind, type RestartResult } from './desktopRestart'
import { getWhatsNewHistory, type WhatsNewEntry } from '../../api/whatsNew'
import { useLanguage } from '../../hooks/useLanguage'
import { STORAGE_KEYS } from '../../storage/keys'
import { isRunActive, mapUpdateState, type UpdateInputs, type UpdateUi } from './updateState'
import type { DemoInputs } from './updateDemo'

// The one place that talks to the update endpoints: loads the status, runs a check, starts an install, polls the run while one is
// active and survives the restart of the app (connection errors are expected then: keep polling with backoff, reconnect, show the
// result and reload when the served version changed, because the old JS bundle must not run against the new server).

/** Compile-time constant: true only in the dev server and in builds made with `--mode e2e`, so the demo code is dropped from every shipped build. */
const DEMO_ENABLED = import.meta.env.DEV || import.meta.env.MODE === 'e2e'
const DEMO_PARAM = 'updateDemo'

const POLL_FAST_MS = 2000
const POLL_SLOW_MS = 5000
const POLL_DOWNLOAD_MS = 1500
const UNREACHABLE_AFTER_S = 15 * 60

// Run id the administrator already looked at by a successful check: its result (triangle, "Aktualisiert auf") no longer shows.
const ACK_KEY = STORAGE_KEYS.updateAckRun
const readAck = (): string | null => {
  try { return localStorage.getItem(ACK_KEY) } catch { return null }
}
const writeAck = (id: string) => {
  try { localStorage.setItem(ACK_KEY, id) } catch { /* storage refused: the result shows again after a reload */ }
}

/** The actions of the Windows program's package (contract 4.5). Not available (and never called) in the server edition. */
export interface DesktopActions {
  /** What a restart would lose right now: the unsaved input of this window (demo: made-up list). */
  lostWork: () => string[]
  /** The server's own list (409 running work) after a refused restart; null until then. */
  serverWork: string | null
  /** Forget the server's list of running work (the dialog closed): the next dialog asks the server again. */
  clearServerWork: () => void
  /** The action in flight. */
  busy: DesktopActionKind | null
  /** The program is closing to install: nothing else is to be started. */
  closing: boolean
  /** The last failed action, until the next one starts or it is dismissed. */
  error: DesktopActionError | null
  clearError: () => void
  /** "Jetzt neu starten" / "Verwerfen und neu starten": backup, close, install, start again. */
  restart: (confirmRunningWork: boolean) => Promise<RestartResult>
  /** "Beim Beenden installieren" (true) and "Vormerkung aufheben" (false). Both ask for the password first (step-up). */
  setApplyOnExit: (enabled: boolean) => Promise<ApplyResult>
  /** "Erneut versuchen" after a failed download. */
  retryDownload: () => Promise<boolean>
}

export interface UpdateController {
  ui: UpdateUi
  status: UpdateStatus | null
  /** The first answer (or failure) of the server is in; before that the state is not known and no window may be closed by it. */
  loaded: boolean
  /** Seconds since the app went away; 0 outside the restart phase. */
  restartSeconds: number
  /** The app has not come back for 15 minutes. */
  unreachable: boolean
  /** Demo switch active (?updateDemo=...): no network, actions are simulated, the step-up is skipped. */
  demo: boolean
  /** "Nach Updates suchen". Never throws; a failure becomes the state "check-failed". */
  check: () => Promise<void>
  /** Starts the install (needs a step-up token, see UpdateWindow). Resolves with the run id, throws the API error. */
  install: (request: UpdateInstallRequest) => Promise<string>
  /** Reloads the status (e.g. after the window closed). */
  refresh: () => Promise<void>
  /** The complete changelog of the channel, newest first ("Alle Änderungen anzeigen"). */
  loadHistory: () => Promise<WhatsNewEntry[]>
  desktop: DesktopActions
}

export const demoRequested = (): boolean => DEMO_ENABLED && new URLSearchParams(window.location.search).has(DEMO_PARAM)

/**
 * enabled: administrators only; for everybody else nothing is requested and the state is the plain icon.
 */
export function useUpdateState(enabled: boolean): UpdateController {
  const { language } = useLanguage()
  const wantsDemo = enabled && demoRequested()
  const live = enabled && !wantsDemo

  const [status, setStatus] = useState<UpdateStatus | null>(null)
  const [run, setRun] = useState<UpdateRun | null>(null)
  const [loaded, setLoaded] = useState(false)
  const [checking, setChecking] = useState(false)
  const [requestError, setRequestError] = useState<UpdateInputs['requestError']>(null)
  const [connectionLost, setConnectionLost] = useState(false)
  const [lostSince, setLostSince] = useState<number | null>(null)
  const [restartSeconds, setRestartSeconds] = useState(0)
  const [ackedRunId, setAckedRunId] = useState<string | null>(readAck)
  const [demoInputs, setDemoInputs] = useState<DemoInputs | null>(null)
  const [desktopBusy, setDesktopBusy] = useState<DesktopActionKind | null>(null)
  const [desktopError, setDesktopError] = useState<DesktopActionError | null>(null)
  const [serverWork, setServerWork] = useState<string | null>(null)
  const [closing, setClosing] = useState(false)

  const baselineVersion = useRef<string | null>(null) // the version this page was loaded against
  const sawOffline = useRef(false)
  const runRef = useRef<UpdateRun | null>(null)
  const demoTimers = useRef<ReturnType<typeof setTimeout>[]>([])
  useEffect(() => { runRef.current = run }, [run])

  const applyStatus = useCallback((s: UpdateStatus) => {
    setStatus(s)
    baselineVersion.current ??= s.currentVersion
    if (s.install?.run) setRun((prev) => (prev && isRunActive(prev) && !isRunActive(s.install!.run!) && prev.runId !== s.install!.run!.runId ? prev : s.install!.run!))
  }, [])

  // ── Status: once on mount; again while another window is checking ───────────────
  const refresh = useCallback(async () => {
    if (!live) return
    try { applyStatus(await getUpdateStatus()) } catch { /* background: an unreachable server simply shows what was known */ }
  }, [live, applyStatus])

  useEffect(() => {
    if (!live) return
    let alive = true
    getUpdateStatus()
      .then((s) => { if (alive) { applyStatus(s); setLoaded(true) } })
      .catch(() => { if (alive) setLoaded(true) })
    return () => { alive = false }
  }, [live, applyStatus])

  const otherWindowChecking = !!status?.checking
  useEffect(() => {
    if (!live || !otherWindowChecking) return
    const timer = setInterval(() => void refresh(), POLL_FAST_MS)
    return () => clearInterval(timer)
  }, [live, otherWindowChecking, refresh])

  // The program's package: poll while it downloads or is verified, and slowly while an offer waits for its download to start by itself
  const packageState = status?.desktop?.state
  const packagePollMs = packageState === 'downloading' || packageState === 'verifying' ? POLL_DOWNLOAD_MS
    : packageState === 'idle' && status?.status === 'update_available' ? POLL_SLOW_MS : 0
  useEffect(() => {
    if (!live || !packagePollMs) return
    const timer = setInterval(() => void refresh(), packagePollMs)
    return () => clearInterval(timer)
  }, [live, packagePollMs, refresh])

  // ── Run: poll while one is active or the app is unreachable ─────────────────────
  const polling = live && (isRunActive(run) || connectionLost)
  useEffect(() => {
    if (!polling) return
    let alive = true
    let timer: ReturnType<typeof setTimeout> | undefined
    let delay = POLL_FAST_MS

    const tick = async () => {
      try {
        const answer = await getUpdateRun()
        if (!alive) return
        const wasActive = isRunActive(runRef.current)
        if (answer?.appOffline) sawOffline.current = true
        // The app answers again: has the version changed behind our back? Then this bundle is stale.
        if (sawOffline.current) {
          try {
            const served = await getServedVersion()
            if (!alive) return
            if (baselineVersion.current && served !== baselineVersion.current) { window.location.reload(); return }
            sawOffline.current = false
          } catch { /* not stable yet: ask again with the next tick */ }
        }
        setConnectionLost(false)
        setLostSince(null)
        setRun(answer)
        delay = POLL_FAST_MS
        if (wasActive && !isRunActive(answer)) void refresh()
      } catch (e) {
        if (!alive) return
        if (isConnectionLost(e)) {
          sawOffline.current = true
          setConnectionLost(true)
          setLostSince((prev) => prev ?? Date.now())
        }
        delay = Math.min(POLL_SLOW_MS, delay + 1000) // backoff while the app is away
      }
      if (alive) timer = setTimeout(() => void tick(), delay)
    }
    timer = setTimeout(() => void tick(), delay)
    return () => { alive = false; clearTimeout(timer) }
  }, [polling, refresh])

  // ── Counter of the restart phase ────────────────────────────────────────────────
  const restartingRun = isRunActive(run) && !!run?.appOffline
  const restartStart = connectionLost ? lostSince : restartingRun ? (run?.updatedAt ? Date.parse(run.updatedAt) : null) : null
  useEffect(() => {
    if (restartStart === null) return
    const timer = setInterval(() => setRestartSeconds(Math.max(0, Math.floor((Date.now() - restartStart) / 1000))), 1000)
    return () => { clearInterval(timer); setRestartSeconds(0) }
  }, [restartStart])

  // ── Actions ─────────────────────────────────────────────────────────────────────
  const clearDemoTimers = () => { demoTimers.current.forEach(clearTimeout); demoTimers.current = [] }
  useEffect(() => clearDemoTimers, [])

  // The demo state is loaded lazily: this import is dead code in a production build (DEMO_ENABLED is a constant false there).
  useEffect(() => {
    if (!wantsDemo || !DEMO_ENABLED) return
    let alive = true
    void import('./updateDemo').then((m) => {
      if (!alive) return
      const key = new URLSearchParams(window.location.search).get(DEMO_PARAM) ?? ''
      document.documentElement.setAttribute(m.DEMO_MARKER, key)
      setDemoInputs(m.demoInputs(key))
      setLoaded(true)
    })
    return () => { alive = false }
  }, [wantsDemo, language])

  const check = useCallback(async () => {
    if (wantsDemo) {
      if (!DEMO_ENABLED) return
      const m = await import('./updateDemo')
      clearDemoTimers()
      for (const step of m.demoCheckScript()) demoTimers.current.push(setTimeout(() => setDemoInputs(step.inputs), step.delay))
      return
    }
    if (!live || checking) return
    setChecking(true)
    setRequestError(null)
    try {
      const s = await checkForUpdates()
      applyStatus(s)
      if (s.status !== 'error') {
        const id = runRef.current?.runId
        if (id && !isRunActive(runRef.current)) { writeAck(id); setAckedRunId(id) }
      }
    } catch (e) {
      const err = extractApiError(e)
      setRequestError({ code: err.code, message: err.message, errorId: err.errorId, details: err.details })
    } finally {
      setChecking(false)
    }
  }, [wantsDemo, live, checking, applyStatus])

  const install = useCallback(async (request: UpdateInstallRequest): Promise<string> => {
    if (wantsDemo) {
      if (!DEMO_ENABLED) return ''
      const m = await import('./updateDemo')
      clearDemoTimers()
      for (const step of m.demoInstallScript()) demoTimers.current.push(setTimeout(() => setDemoInputs(step.inputs), step.delay))
      return 'demo'
    }
    const { runId } = await installUpdate(request)
    sawOffline.current = false
    setRequestError(null)
    setRun({ runId, state: 'queued', progress: 0, fromVersion: status?.currentVersion ?? '', targetVersion: request.targetVersion, startedAt: new Date().toISOString() })
    return runId
  }, [wantsDemo, status?.currentVersion])

  // ── Windows program: restart, install on exit, retry ────────────────────────────
  const failDesktop = useCallback((kind: DesktopActionKind, e: unknown): ApiError => {
    const err = extractApiError(e)
    setDesktopError({ kind, error: err })
    return err
  }, [])

  const { run: withStepUp } = useStepUp()

  const restart = useCallback(async (confirmRunningWork: boolean): Promise<RestartResult> => {
    if (closing) return 'started'
    if (wantsDemo) { setClosing(true); return 'started' }
    setDesktopBusy('restart')
    setDesktopError(null)
    setServerWork((cur) => serverWorkOnRestart(cur, confirmRunningWork))
    try {
      await withStepUp(() => restartDesktopUpdate(confirmRunningWork))
      setClosing(true) // the program closes: connection errors from here on are expected
      return 'started'
    } catch (e) {
      if (isStepUpCancelled(e)) return 'cancelled'
      const err = extractApiError(e)
      if (isRunningWorkRefusal(err, confirmRunningWork)) { setServerWork(err.message); return 'running-work' }
      failDesktop('restart', e)
      return 'failed'
    } finally {
      setDesktopBusy(null)
    }
  }, [closing, wantsDemo, failDesktop, withStepUp])

  const clearServerWork = useCallback(() => setServerWork(null), [])

  const setApplyOnExit = useCallback(async (enabled: boolean): Promise<ApplyResult> => {
    if (wantsDemo) {
      if (!DEMO_ENABLED) return 'failed'
      const m = await import('./updateDemo')
      setDemoInputs(m.demoInputs(enabled ? 'desktop-scheduled' : 'desktop-ready'))
      return 'done'
    }
    setDesktopBusy('schedule')
    setDesktopError(null)
    try {
      await withStepUp(() => setDesktopApplyOnExit(enabled))
      await refresh()
      return 'done'
    } catch (e) {
      if (isStepUpCancelled(e)) return 'cancelled'
      failDesktop('schedule', e)
      return 'failed'
    } finally {
      setDesktopBusy(null)
    }
  }, [wantsDemo, refresh, failDesktop, withStepUp])

  const retryDownload = useCallback(async (): Promise<boolean> => {
    if (wantsDemo) {
      if (!DEMO_ENABLED) return false
      const m = await import('./updateDemo')
      clearDemoTimers()
      for (const step of m.demoRetryScript()) demoTimers.current.push(setTimeout(() => setDemoInputs(step.inputs), step.delay))
      return true
    }
    setDesktopBusy('retry')
    setDesktopError(null)
    try {
      await retryDesktopDownload()
      await refresh()
      return true
    } catch (e) {
      failDesktop('retry', e)
      return false
    } finally {
      setDesktopBusy(null)
    }
  }, [wantsDemo, refresh, failDesktop])

  const demoLost = demoInputs?.lostWork
  const lostWork = useCallback((): string[] => (wantsDemo ? (demoLost ?? []) : getRunningWork()), [wantsDemo, demoLost])
  const clearDesktopError = useCallback(() => setDesktopError(null), [])

  const loadHistory = useCallback(async (): Promise<WhatsNewEntry[]> => {
    if (wantsDemo) return DEMO_ENABLED ? (await import('./updateDemo')).demoHistory() : []
    return (await getWhatsNewHistory(0)).entries
  }, [wantsDemo])

  // ── The state ───────────────────────────────────────────────────────────────────
  const inputs: UpdateInputs = demoInputs && wantsDemo
    ? { admin: true, status: demoInputs.status, run: demoInputs.run, checking: demoInputs.checking, requestError: demoInputs.requestError, connectionLost: demoInputs.connectionLost, ackedRunId: null, loaded: true }
    : { admin: enabled, status, run, checking, requestError, connectionLost, ackedRunId, loaded }
  const ui = useMemo(
    () => mapUpdateState(inputs),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the inputs object is rebuilt each render; its parts are the dependencies
    [inputs.admin, inputs.loaded, inputs.status, inputs.run, inputs.checking, inputs.requestError, inputs.connectionLost, inputs.ackedRunId],
  )

  useEffect(() => {
    setUpdateRestarting(ui.state === 'restarting' || closing)
    return () => setUpdateRestarting(false)
  }, [ui.state, closing])

  const demoSeconds = demoInputs && wantsDemo ? demoInputs.restartSeconds : 0
  const seconds = wantsDemo ? demoSeconds : restartSeconds
  return {
    ui,
    status: inputs.status,
    loaded: wantsDemo ? !!demoInputs : loaded,
    restartSeconds: ui.state === 'restarting' ? seconds : 0,
    unreachable: ui.state === 'restarting' && seconds >= UNREACHABLE_AFTER_S,
    demo: wantsDemo,
    check,
    install,
    refresh,
    loadHistory,
    desktop: { lostWork, serverWork, clearServerWork, busy: desktopBusy, closing, error: desktopError, clearError: clearDesktopError, restart, setApplyOnExit, retryDownload },
  }
}
