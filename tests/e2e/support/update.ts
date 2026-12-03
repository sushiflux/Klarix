// Shared data of the update specs: the states of the demo switch (?updateDemo=<state>, only in builds made with "--mode e2e") with the
// texts they must show in German and English, and the helpers that put the real backend of the stack into the situations the API specs need
// (platform, heartbeat of the updater, release feed). Everything here is invented: versions, names, file names.
import { existsSync, mkdirSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { expect } from '@playwright/test'
import { APP_DIR, FEED_PATH, UPDATE_DIR } from '../scripts/config.ts'
import type { ApiClient } from './api.ts'

export type Language = 'de' | 'en'

/** The version the demo offers and the one it pretends to run (src/components/update/updateDemo.ts). */
export const DEMO_NEW = 'v2026.12.12.0.88'
export const DEMO_OLD = 'v2026.12.11.0.5067'

export type UiState =
  | 'unknown' | 'dev' | 'checking' | 'up-to-date' | 'available' | 'available-manual' | 'installing' | 'restarting'
  | 'succeeded' | 'check-failed' | 'not-installed' | 'rolled-back' | 'recovery-skipped' | 'rollback-failed'
export type Mark = 'plain' | 'dot' | 'ring-dot' | 'ring-spin-dot' | 'warn'

export interface DemoState {
  /** The value of ?updateDemo=. */
  key: string
  /** The state the real mapping makes of it (data-state of the icon and of the slot). */
  state: UiState
  mark: Mark
  /** Tooltip and aria-label of the "i" in the top bar. */
  label: Record<Language, string>
  /** The status line of the slot. */
  status: Record<Language, string | RegExp>
  /** Is the one button of the slot that is filled the main action ("Details" / "Fortschritt anzeigen"), the check, or none. */
  filled: 'check' | 'main' | 'none'
  /** Is "Nach Updates suchen" clickable (false: disabled with a reason, aria-disabled). */
  checkEnabled: boolean
  /** The window can be opened from the slot. */
  hasWindow: boolean
}

const AVAILABLE = { de: `Update verfügbar · ${DEMO_NEW}`, en: `Update available · ${DEMO_NEW}` }
const DOT = { de: 'Info · Update verfügbar', en: 'Info · Update available' }

/** Every state of the demo (the table of the plan, section 3). */
export const DEMO_STATES: DemoState[] = [
  { key: 'unknown', state: 'unknown', mark: 'plain', label: { de: 'Info', en: 'Info' }, status: { de: 'Noch nicht nach Updates gesucht', en: 'No update check yet' }, filled: 'check', checkEnabled: true, hasWindow: false },
  { key: 'dev', state: 'dev', mark: 'plain', label: { de: 'Info', en: 'Info' }, status: { de: 'Entwicklungsversion: keine Update-Suche', en: 'Development build: no update check' }, filled: 'none', checkEnabled: false, hasWindow: false },
  { key: 'checking', state: 'checking', mark: 'plain', label: { de: 'Info', en: 'Info' }, status: { de: 'Suche nach Updates …', en: 'Checking for updates …' }, filled: 'check', checkEnabled: false, hasWindow: false },
  { key: 'up-to-date', state: 'up-to-date', mark: 'plain', label: { de: 'Info', en: 'Info' }, status: { de: 'Klarix ist auf dem neuesten Stand', en: 'Klarix is up to date' }, filled: 'none', checkEnabled: true, hasWindow: false },
  { key: 'available', state: 'available', mark: 'dot', label: DOT, status: AVAILABLE, filled: 'main', checkEnabled: true, hasWindow: true },
  { key: 'available-manual', state: 'available-manual', mark: 'dot', label: DOT, status: AVAILABLE, filled: 'main', checkEnabled: true, hasWindow: true },
  // Docker without a usable updater because the app may not read its exchange folder (PUID/PGID differ): the manual state plus a hint in the window
  { key: 'updater-denied', state: 'available-manual', mark: 'dot', label: DOT, status: AVAILABLE, filled: 'main', checkEnabled: true, hasWindow: true },
  { key: 'available-unraid', state: 'available-manual', mark: 'dot', label: DOT, status: AVAILABLE, filled: 'main', checkEnabled: true, hasWindow: true },
  {
    key: 'installing', state: 'installing', mark: 'ring-dot',
    label: { de: 'Info · Update wird installiert 28 %', en: 'Info · Installing update 28 %' },
    status: { de: /^Update wird installiert · Schritt \d+ von \d+: .+/, en: /^Installing update · step \d+ of \d+: .+/ },
    filled: 'main', checkEnabled: false, hasWindow: true,
  },
  {
    key: 'restarting', state: 'restarting', mark: 'ring-spin-dot', label: { de: 'Info · Klarix startet neu', en: 'Info · Klarix is restarting' },
    status: { de: 'Klarix wird neu gestartet …', en: 'Klarix is restarting …' }, filled: 'main', checkEnabled: false, hasWindow: true,
  },
  { key: 'succeeded', state: 'succeeded', mark: 'plain', label: { de: 'Info', en: 'Info' }, status: { de: `Aktualisiert auf ${DEMO_NEW}`, en: `Updated to ${DEMO_NEW}` }, filled: 'none', checkEnabled: true, hasWindow: true },
  {
    key: 'check-failed', state: 'check-failed', mark: 'warn', label: { de: 'Info · Update-Suche fehlgeschlagen', en: 'Info · Update check failed' },
    status: { de: 'Update-Suche fehlgeschlagen · update.check_failed', en: 'Update check failed · update.check_failed' }, filled: 'main', checkEnabled: true, hasWindow: true,
  },
  {
    key: 'not-installed', state: 'not-installed', mark: 'warn', label: { de: 'Info · Update fehlgeschlagen', en: 'Info · Update failed' },
    status: { de: 'Update nicht installiert · updater.disk_space', en: 'Update not installed · updater.disk_space' }, filled: 'main', checkEnabled: true, hasWindow: true,
  },
  {
    key: 'rolled-back', state: 'rolled-back', mark: 'warn',
    label: { de: 'Info · Update fehlgeschlagen, alte Version wiederhergestellt', en: 'Info · Update failed, previous version restored' },
    status: { de: `Update fehlgeschlagen · ${DEMO_OLD} läuft wieder`, en: `Update failed · ${DEMO_OLD} is running again` }, filled: 'main', checkEnabled: true, hasWindow: true,
  },
  {
    key: 'recovery-skipped', state: 'recovery-skipped', mark: 'warn',
    label: { de: 'Info · Update unterbrochen, nichts zurückgesetzt', en: 'Info · Update interrupted, nothing reset' },
    status: { de: 'Update unterbrochen · nichts zurückgesetzt', en: 'Update interrupted · nothing reset' }, filled: 'main', checkEnabled: true, hasWindow: true,
  },
  {
    key: 'rollback-failed', state: 'rollback-failed', mark: 'warn',
    label: { de: 'Info · Update fehlgeschlagen, Eingriff nötig', en: 'Info · Update failed, action needed' },
    status: { de: 'Update fehlgeschlagen · Eingriff nötig', en: 'Update failed · action needed' }, filled: 'main', checkEnabled: true, hasWindow: true,
  },
]

/**
 * The Windows program's states in the gallery (`desktop-*`): the data-state each one makes of the real mapping (updateState.ts). They have no
 * server-edition icon table here; the gallery tests check their state and that their slot has the same box as every other.
 */
export const DESKTOP_GALLERY: { key: string; state: string }[] = [
  { key: 'desktop-available', state: 'available-desktop' },
  { key: 'desktop-downloading', state: 'downloading' },
  { key: 'desktop-verifying', state: 'verifying' },
  { key: 'desktop-ready', state: 'ready' },
  { key: 'desktop-ready-newer-failed', state: 'ready' },
  { key: 'desktop-scheduled', state: 'scheduled' },
  { key: 'desktop-failed', state: 'download-failed' },
  { key: 'desktop-unsupported-dev', state: 'unsupported' },
  { key: 'desktop-unsupported-installed', state: 'unsupported' },
]

export const TEXTS = {
  de: { locale: 'de-DE', check: 'Nach Updates suchen', details: 'Details', progress: 'Fortschritt anzeigen', infoPlain: 'Info', slot: 'Updates' },
  en: { locale: 'en-GB', check: 'Check for updates', details: 'Details', progress: 'Show progress', infoPlain: 'Info', slot: 'Updates' },
} as const

/** The settings page "Hilfe und Info" (the page of the "i") with a demo state; extra query parts are appended. */
export const demoPath = (key: string, extra = '') => `/profile?tab=help&updateDemo=${key}${extra}`

// ── The real backend: platform, updater heartbeat, release feed ──────────────────────────────────────────────────────

const SETTINGS_FILE = join(APP_DIR, 'appsettings.Production.json')

/** Writes a file so that nobody ever sees it half written (a configuration reload of the host reads a torn file as an error). */
function writeAtomic(path: string, text: string) {
  const temp = `${path}.${process.pid}.tmp`
  writeFileSync(temp, text)
  renameSync(temp, path)
}

/**
 * Switches the platform the running backend detects: "docker" (a container host, where the updater exists), "unraid" (the platform owns the
 * update) or "default" (whatever this machine is). The backend reads its configuration through a reloading JSON file next to its binaries, so
 * this needs no restart; the call returns when the backend reports the new platform.
 */
export async function setPlatform(admin: ApiClient, platform: 'docker' | 'unraid' | 'default') {
  if (platform === 'default') rmSync(SETTINGS_FILE, { force: true })
  else if (platform === 'unraid') writeAtomic(SETTINGS_FILE, JSON.stringify({ HOST_OS: 'Unraid' }))
  else writeAtomic(SETTINGS_FILE, JSON.stringify({ DOTNET_RUNNING_IN_CONTAINER: 'true', HOST_OS: '' }))
  if (platform === 'default') return
  const expected = platform
  await expect.poll(async () => (await admin.call('GET', '/updates')).body?.platform, { message: `the backend switches to the platform ${platform}`, timeout: 20_000 }).toBe(expected)
}

const timestamp = (date = new Date()) => date.toISOString().replace(/\.\d{3}Z$/, 'Z')

export interface Heartbeat {
  /** Age of the heartbeat in seconds (default 0 = fresh; the app treats one older than 90 s as "no updater"). */
  ageSeconds?: number
  protocol?: number
  version?: string
  ready?: boolean
  notReadyCode?: string
  channelTag?: 'latest' | 'beta' | 'nightly'
}

/** The updater's heartbeat file in the folder shared with the app (the layout of backend/Versioning/UpdateProtocol.cs). */
export function writeHeartbeat(options: Heartbeat = {}) {
  mkdirSync(UPDATE_DIR, { recursive: true })
  const ready = options.ready ?? true
  const body: Record<string, unknown> = {
    schema: 2,
    protocol: options.protocol ?? 2,
    version: options.version ?? 'v2026.12.12.0.88',
    heartbeatAt: timestamp(new Date(Date.now() - (options.ageSeconds ?? 0) * 1000)),
    dockerOk: true,
    project: 'klarix',
    service: 'klarix',
    channelTag: options.channelTag ?? 'latest',
    ready,
  }
  if (!ready && options.notReadyCode) body.notReadyCode = options.notReadyCode
  writeAtomic(join(UPDATE_DIR, 'updater.json'), JSON.stringify(body))
}

/** Empties the shared folder (heartbeat, request, status, runs): no updater. */
export function clearUpdateDir() {
  mkdirSync(UPDATE_DIR, { recursive: true })
  for (const name of readdirSync(UPDATE_DIR)) rmSync(join(UPDATE_DIR, name), { recursive: true, force: true })
}

export const requestFile = () => join(UPDATE_DIR, 'request.json')
export const readRequest = (): { text: string; json: Record<string, any> } | null => {
  if (!existsSync(requestFile())) return null
  const text = readFileSync(requestFile(), 'utf8')
  return { text, json: JSON.parse(text) }
}

/** A release of the invented feed: GitHub's list format, as the app's update check reads it. `tag` is e.g. "v2026.12.40" (release channel). */
export function publishRelease(tag: string, notes = '') {
  const release = {
    tag_name: tag,
    draft: false,
    prerelease: false,
    html_url: `https://github.com/sushiflux/Klarix/releases/tag/${tag}`,
    published_at: timestamp(),
    body: notes,
  }
  writeAtomic(FEED_PATH, JSON.stringify([release]))
}

/** The feed offers nothing. */
export function emptyFeed() {
  rmSync(FEED_PATH, { force: true })
}

// ── What the updater writes: the status of a run ─────────────────────────────────────────────────────────────────────

export const statusFile = () => join(UPDATE_DIR, 'status.json')

/** status.json as the updater would write it (UpdateProtocol layout). Members of `run` override the defaults. */
export function writeStatus(run: Record<string, unknown>) {
  mkdirSync(UPDATE_DIR, { recursive: true })
  const at = (secondsAgo: number) => timestamp(new Date(Date.now() - secondsAgo * 1000))
  writeAtomic(statusFile(), JSON.stringify({
    schema: 2, stepIndex: 0, stepCount: 9, progress: 0, steps: [], appOffline: false,
    startedAt: at(120), updatedAt: at(5), ...run,
  }))
}

/** runs/<id>.log, the copy of the run log the app serves to the "Details" window. */
export function writeRunLog(runId: string, text: string) {
  mkdirSync(join(UPDATE_DIR, 'runs'), { recursive: true })
  writeAtomic(join(UPDATE_DIR, 'runs', `${runId}.log`), text)
}

export { timestamp }
