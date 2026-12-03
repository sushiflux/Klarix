import axios, { type AxiosError } from 'axios'
import api from './client'
import { currentLanguage } from '../i18n'
import { STORAGE_KEYS } from '../storage/keys'
import type { WhatsNewEntry } from './whatsNew'
import { tidyDisplay } from './version'

// The update check and the one-click update for Docker Compose. All endpoints are administrator-only.

export type UpdateCheckFrequency = 'start' | 'daily' | 'weekly' | 'manual'

export interface UpdateLatest {
  tag: string
  version: string
  display: string
  channel: string
  publishedAt?: string
  url?: string
  notes?: string
  /** Changelog entries newer than the installed version, newest first (parsed from the release notes). */
  entries?: WhatsNewEntry[]
}

/** One of the nine steps of the updater (plus three of a rollback), in the order they run. */
export type UpdateStepId =
  | 'preflight' | 'fetch_list' | 'pull' | 'stop_app' | 'backup' | 'backup_verify' | 'start_app' | 'health' | 'cleanup'
  | 'rollback_image' | 'rollback_database' | 'rollback_health'

export type UpdateRunState = 'queued' | 'idle' | 'running' | 'succeeded' | 'refused' | 'failed' | 'rolled_back' | 'rollback_failed' | 'interrupted'

export interface UpdateRunStep {
  id: UpdateStepId
  state: 'pending' | 'running' | 'done' | 'failed' | 'skipped'
  startedAt?: string
  endedAt?: string
}

export interface UpdateRunError {
  /** `update.*` or `updater.*`. */
  code: string
  /** Complete text in the language of the request; built by the app from the updater's code and parameters. */
  message: string
  errorId?: string
  /** Technical text of the updater (administrators only, at most 8 KB). */
  details?: string
}

export interface UpdateRun {
  runId: string
  state: UpdateRunState
  step?: UpdateStepId
  stepIndex?: number
  stepCount?: number
  /** 0..100 */
  progress?: number
  steps?: UpdateRunStep[]
  fromVersion: string
  targetVersion: string
  appOffline?: boolean
  migrationsRan?: boolean
  databaseRestored?: boolean
  backupFile?: string
  startedAt?: string
  updatedAt?: string
  finishedAt?: string
  requestedBy?: { userId: number; userName: string }
  error?: UpdateRunError
}

export type UpdateInstallMode = 'one_click' | 'manual' | 'platform' | 'desktop' | 'none'

export interface UpdateInstallInfo {
  mode: UpdateInstallMode
  /** Only with platform docker. */
  updater?: { present: boolean; version?: string; protocolOk: boolean; ready: boolean; notReadyCode?: string; /** Set with present false when the app may not read the updater's exchange folder (usually PUID/PGID differ). */ problem?: 'access_denied' }
  /** The active or last run; stays until the next run starts. */
  run?: UpdateRun
}

export interface UpdateStatus {
  status: 'disabled' | 'never' | 'up_to_date' | 'update_available' | 'error'
  /** The backend sends `dev` (development build) or `not-installed` (Windows program started from a copy that was not installed with the setup). */
  disabledReason?: 'dev' | 'not-installed'
  currentVersion: string
  currentDisplay: string
  currentChannel: string
  checkChannel?: string
  checkFrequency?: UpdateCheckFrequency
  /** True while a check request to the release source is in flight on the server (also started by another window). */
  checking?: boolean
  checkedAt?: string
  updateAvailable: boolean
  latest?: UpdateLatest
  error?: { code: string; message: string; errorId?: string; details?: string }
  /** Who started the failed check; the info icon shows the warning triangle only for `manual`. */
  errorSource?: 'manual' | 'automatic'
  platform?: 'docker' | 'unraid' | 'windows-desktop' | 'other'
  /** Image of the container (docker and unraid) and the tag of the checked channel (nightly, beta or latest); absent with an older backend. */
  image?: string
  imageTag?: 'nightly' | 'beta' | 'latest'
  /** Update command, only for docker (null for unraid). */
  command?: string | null
  install?: UpdateInstallInfo
  /** Only with platform windows-desktop: the state of the download in the program (contract 4.3). */
  desktop?: DesktopUpdateInfo
}

/** Windows program: where the update package of the program is. The backend omits null fields; check with `!= null`. */
export type DesktopUpdateState = 'unsupported' | 'idle' | 'downloading' | 'verifying' | 'ready' | 'scheduled' | 'failed'
export type DesktopUnsupportedReason = 'dev' | 'not-installed'
export interface DesktopUpdateError { code: string; message: string; errorId?: string; details?: string }
export interface DesktopUpdateInfo {
  state: DesktopUpdateState
  unsupportedReason?: DesktopUnsupportedReason | null
  /** The version being downloaded / ready / scheduled / failed. */
  version?: string | null
  display?: string | null
  channel?: string | null
  percent?: number | null
  bytesTotal?: number | null
  /** The download or verification of `version` failed. */
  error?: DesktopUpdateError | null
  /** A package is ready, but its newer successor failed: the older one stays, this explains why there is no newer one. */
  newerFailed?: { version: string; display?: string | null; error?: DesktopUpdateError | null } | null
}

export interface UpdateInstallRequest {
  /** `latest.version` of the current check. */
  targetVersion: string
  /** True after the administrator confirmed "Trotzdem aktualisieren" because a bank sync is running. */
  confirmRunningWork?: boolean
}

/** Drops the empty parentheses of a development version ("v1.2.3 ()") from every readable version string of a status. */
export function tidyStatus(s: UpdateStatus): UpdateStatus {
  const tidy = (d?: string | null) => (d ? tidyDisplay(d) : d)
  return {
    ...s,
    currentDisplay: tidyDisplay(s.currentDisplay),
    latest: s.latest ? { ...s.latest, display: tidyDisplay(s.latest.display) } : s.latest,
    desktop: s.desktop
      ? { ...s.desktop, display: tidy(s.desktop.display), newerFailed: s.desktop.newerFailed ? { ...s.desktop.newerFailed, display: tidy(s.desktop.newerFailed.display) } : s.desktop.newerFailed }
      : s.desktop,
  }
}
export const getUpdateStatus = () => api.get<UpdateStatus>('/updates').then((r) => tidyStatus(r.data))
export const checkForUpdates = () => api.post<UpdateStatus>('/updates/check').then((r) => tidyStatus(r.data))

/**
 * Starts the one-click update. Needs step-up: call it through `useStepUp().run(...)`, the client adds the X-Klarix-StepUp header.
 * Answers 202 with the run id; 409 codes: update.platform_manual, updater_unavailable, updater_outdated, not_available, target_mismatch,
 * busy, running_work (confirm and repeat with confirmRunningWork).
 */
export const installUpdate = (body: UpdateInstallRequest) => api.post<{ runId: string }>('/updates/install', body).then((r) => r.data)

/** Complete text of the run log (at most 256 KB, the server sends the last part of a longer one). */
export const getUpdateRunLog = (runId: string) =>
  api.get<string>(`/updates/run/${encodeURIComponent(runId)}/log`, { responseType: 'text', transformResponse: (d: unknown) => d }).then((r) => String(r.data ?? ''))

// ── Windows program: download, restart, install on exit (admin, CSRF header, desktop only; the server answers 404 elsewhere) ──

/** Starts the download again after a failure. The state arrives with the next GET /updates. */
export const retryDesktopDownload = () => api.post('/updates/desktop/download').then(() => undefined)

/**
 * "Jetzt neu starten": the program closes, installs and starts again. 409 `update.desktop.running_work` carries the text that lists
 * the server's running work (e.g. a bank sync waiting for a TAN); repeat with `confirmRunningWork: true` after the administrator agreed.
 * 409 `update.desktop.backup_failed`: nothing was installed.
 */
export const restartDesktopUpdate = (confirmRunningWork: boolean) => api.post('/updates/desktop/restart', { confirmRunningWork }).then(() => undefined)

/** "Beim Beenden installieren" on or off ("Vormerkung aufheben"). */
export const setDesktopApplyOnExit = (enabled: boolean) => api.put('/updates/desktop/apply-on-exit', { enabled }).then(() => undefined)

// ── Quiet requests for the reconnect phase ────────────────────────────────────
// While the app restarts every request fails. The shared client reports that to the full-page "server not reachable" layer, which would
// cover the update window. These two calls therefore use an own instance without those interceptors; the refresh of an expired
// access token still happens through the shared client (one retry on 401).

const quiet = axios.create({ baseURL: '/api', timeout: 8000, headers: { 'X-Klarix-Request': '1' } })

function quietConfig() {
  const token = localStorage.getItem(STORAGE_KEYS.token)
  return { headers: { 'Accept-Language': currentLanguage(), ...(token ? { Authorization: `Bearer ${token}` } : {}) } }
}

/** The active or last run, or null when none is known (HTTP 204). Does not trigger the global "server not reachable" page. */
export async function getUpdateRun(): Promise<UpdateRun | null> {
  try {
    const r = await quiet.get<UpdateRun>('/updates/run', quietConfig())
    return r.status === 204 || !r.data ? null : r.data
  } catch (e) {
    if ((e as AxiosError).response?.status === 401) {
      const r = await api.get<UpdateRun>('/updates/run')
      return r.status === 204 || !r.data ? null : r.data
    }
    throw e
  }
}

/** The version the server runs now (anonymous endpoint), without the global "server not reachable" page. */
export const getServedVersion = () => quiet.get<{ version: string }>('/version').then((r) => r.data.version)

/** True when a failed request means "the app is not there right now" (no answer, gateway error), not an answer of the app itself. */
export function isConnectionLost(e: unknown): boolean {
  if (!axios.isAxiosError(e)) return false
  if (!e.response) return true
  const status = e.response.status
  const data: unknown = e.response.data
  const klarixShape = typeof data === 'object' && data !== null && 'code' in data
  return (status === 502 || status === 503 || status === 504 || status === 500) && !klarixShape
}

// Set by the update state while the app is expected to be down, so the global "server not reachable" layer can stay out of the way.
let restarting = false
export const setUpdateRestarting = (value: boolean) => { restarting = value }
export const isUpdateRestarting = () => restarting
