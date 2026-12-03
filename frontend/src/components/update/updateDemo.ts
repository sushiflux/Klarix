import type { UpdateRun, UpdateRunStep, UpdateStatus, UpdateStepId } from '../../api/updates'
import type { WhatsNewArea, WhatsNewCategory, WhatsNewContent, WhatsNewEntry } from '../../api/whatsNew'
import { currentLanguage } from '../../i18n'

// Demo switch of the update display (rule "Notice: the info icon": dev builds show every state with made-up data, for looking at it
// and for the browser tests). `?updateDemo=<state>` shows one state, `?updateDemo=gallery` all of them side by side on the update slot.
// This module is only ever loaded through a dynamic import() behind `import.meta.env.DEV || MODE === 'e2e'` and is therefore not part of
// any shipped build; CI greps the production bundle for DEMO_MARKER. Everything here is invented: versions, names, file names, sizes.

export const DEMO_MARKER = 'klarix-update-demo'

export const DEMO_STATE_KEYS = [
  'unknown', 'dev', 'checking', 'up-to-date', 'available', 'available-manual', 'available-unraid',
  'installing', 'restarting', 'succeeded', 'check-failed', 'not-installed', 'rolled-back', 'recovery-skipped', 'rollback-failed', 'updater-denied',
  // Windows program (contract 4.3): every state of the package; the restart dialog opens with ?dialog=update-restart
  'desktop-available', 'desktop-downloading', 'desktop-verifying', 'desktop-ready', 'desktop-ready-newer-failed', 'desktop-scheduled',
  'desktop-failed', 'desktop-unsupported-dev', 'desktop-unsupported-installed',
] as const
export type DemoStateKey = (typeof DEMO_STATE_KEYS)[number]

export interface DemoInputs {
  status: UpdateStatus
  run: UpdateRun | null
  checking: boolean
  requestError: { code: string; message: string; errorId?: string; details?: string } | null
  connectionLost: boolean
  restartSeconds: number
  /** Windows program: the running work the restart dialog lists (the demo has no real registry). */
  lostWork?: string[]
}

const OLD = 'v2026.12.11.0.5067'
const NEW = 'v2026.12.12.0.88'
const NEWER = 'v2026.12.13.0.91'
const DESKTOP_BYTES = 74_448_896 // 71 MB
const BACKUP = 'klarix-2026.12.11.0.5067-to-2026.12.12.0.88-20261201-140512.db'
const iso = (minutesAgo: number) => new Date(Date.now() - minutesAgo * 60_000).toISOString()
const de = () => currentLanguage() === 'de'

// ── Changelog of the new version (invented) ───────────────────────────────────

const line = (category: WhatsNewCategory, textDe: string, textEn: string) => ({ category, emoji: '', text: de() ? textDe : textEn, maintenance: false })
const area = (nameDe: string, nameEn: string, lines: WhatsNewArea['lines'], isGeneral = false): WhatsNewArea => ({ name: de() ? nameDe : nameEn, isGeneral, lines })

function content(): WhatsNewContent {
  return {
    areas: [
      area('Konten und Bankanbindung', 'Accounts and bank sync', [
        line('new', 'Konten lassen sich jetzt mit einer eigenen Farbe markieren.', 'Accounts can now be marked with a colour of their own.'),
        line('fix', 'Die Synchronisierung merkt sich die zuletzt gewählte TAN-Methode.', 'Sync remembers the TAN method you chose last.'),
      ]),
      area('Budget, Ziele und Schulden', 'Budget, goals and debts', [
        line('change', 'Sparziele zeigen jetzt, wie viele Monate bis zum Zielbetrag fehlen.', 'Savings goals now show how many months are left until the target amount.'),
      ]),
      area('Anmeldung und Konto', 'Sign-in and account', [
        line('security', 'Nach einer Passwortänderung enden alle anderen Sitzungen sofort.', 'After a password change all other sessions end at once.'),
      ]),
      area('Allgemein', 'General', [{ category: 'change', emoji: '🔧', text: de() ? 'Interne Verbesserungen und aktualisierte Bibliotheken.' : 'Internal improvements and updated libraries.', maintenance: true }], true),
    ],
    adminAreas: [
      area('Verwaltung', 'Administration', [
        line('new', 'Updates lassen sich mit einem Klick einspielen, mit Sicherung und automatischer Rückkehr zur alten Version.', 'Updates can be installed with one click, with a backup and an automatic return to the old version.'),
      ]),
    ],
  }
}

function entry(version: string, channel: string, lines?: WhatsNewArea['lines']): WhatsNewEntry {
  const c: WhatsNewContent = lines ? { areas: [area('Oberfläche', 'Interface', lines)], adminAreas: [] } : content()
  return { version, display: `${version} (α)`, channel, content: { de: c, en: c } }
}

/** The entry of the offered version (what `latest.entries` carries). */
export const demoEntries = (): WhatsNewEntry[] => [entry(NEW, 'nightly')]

/** The shipped history for "Alle Änderungen anzeigen" (newest first), older than the installed version. */
export const demoHistory = (): WhatsNewEntry[] => [
  entry(OLD, 'nightly', [line('change', 'Die Seitenleiste zeigt überschrittene Budgets als kleine Zahl.', 'The sidebar shows budgets over their plan as a small count.')]),
  entry('v2026.12.9.0.40', 'nightly', [line('new', 'Konten können archiviert werden.', 'Accounts can be archived.')]),
]

// ── Server data per state ─────────────────────────────────────────────────────

function status(over: Partial<UpdateStatus> = {}): UpdateStatus {
  return {
    status: 'update_available', currentVersion: OLD, currentDisplay: `${OLD} (α)`, currentChannel: 'nightly', checkChannel: 'nightly', checkFrequency: 'start',
    checking: false, checkedAt: iso(1), updateAvailable: true, platform: 'docker', command: 'docker compose pull && docker compose up -d',
    image: 'ghcr.io/sushiflux/klarix', imageTag: 'nightly',
    latest: { tag: `${NEW}-nightly`, version: NEW, display: `${NEW} (α)`, channel: 'nightly', publishedAt: '2026-12-01T10:00:00Z', url: 'https://github.com/sushiflux/Klarix/releases/tag/v2026.12.12.0.88-nightly', entries: demoEntries() },
    install: { mode: 'one_click', updater: { present: true, version: NEW, protocolOk: true, ready: true } },
    ...over,
  }
}

const upToDate = (): UpdateStatus => status({ status: 'up_to_date', updateAvailable: false, latest: undefined, checkedAt: iso(0.5) })

const stepList = (states: Partial<Record<UpdateStepId, UpdateRunStep['state']>>): UpdateRunStep[] => {
  const order: UpdateStepId[] = ['preflight', 'fetch_list', 'pull', 'stop_app', 'backup', 'backup_verify', 'start_app', 'health', 'cleanup', 'rollback_database', 'rollback_image', 'rollback_health']
  let t = 6
  return order.filter((id) => states[id] !== undefined).map((id): UpdateRunStep => {
    const s = states[id]!
    const startedAt = iso(t)
    t -= 0.4
    return { id, state: s, startedAt, endedAt: s === 'done' || s === 'failed' ? iso(t) : undefined }
  })
}

const baseRun = (over: Partial<UpdateRun>): UpdateRun => ({
  runId: '3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11', state: 'running', fromVersion: OLD, targetVersion: NEW, startedAt: iso(3), updatedAt: iso(0.1),
  requestedBy: { userId: 1, userName: 'Max Muster' }, ...over,
})

const errorText = (code: string): { message: string; details: string } => {
  const text: Record<string, [string, string, string]> = {
    'updater.disk_space': [
      'Zu wenig Platz für die Sicherung: 3600 MB nötig, 2400 MB frei. Es wurde nichts verändert.',
      'Not enough space for the backup: 3600 MB needed, 2400 MB free. Nothing was changed.',
      'step: preflight (1/9)\n/backups: 2400 MB free, 3600 MB required',
    ],
    'updater.health_timeout': [
      'Die neue Version war nach 300 Sekunden nicht gesund. Die alte Version und ihre Daten wurden wiederhergestellt.',
      'The new version was not healthy after 300 seconds. The old version and its data were restored.',
      `step: health (8/9)\nbackup: ${BACKUP} (verified, sha256 9c1e…4fa2)\ndatabase: klarix.db restored from the backup (failed state kept as klarix.db.failed-20261201140742)\nlast line: GET /api/health -> timeout (300 s)`,
    ],
    'updater.recovery_skipped': [
      'Der Updater wurde mitten im Update gestoppt und hat beim Neustart nichts zurückgesetzt, weil Klarix inzwischen von Hand geändert wurde oder zu lange weiterlief (installation_changed). Klarix läuft so, wie es jetzt eingerichtet ist. Was vom Update übrig ist und wie du es entfernst, steht im Protokoll des Updaters.',
      "The updater was stopped in the middle of the update and reset nothing when it started again, because Klarix had been changed by hand in the meantime or kept running for too long (installation_changed). Klarix runs as it is set up now. What is left of the update and how to remove it is in the updater's log.",
      'step: start_app (7/9)\nreason: installation_changed\nleft over: image klarix-rollback, failed state klarix.db.failed-20261201140742',
    ],
    'updater.rollback_failed': [
      'Die Wiederherstellung ist fehlgeschlagen (die SQLite-Sicherung konnte nicht zurückgespielt werden). Klarix braucht deine Hilfe: die genauen Schritte stehen im Protokoll des Updaters.',
      "The rollback failed (the SQLite backup could not be restored). Klarix needs your help: the exact steps are in the updater's log.",
      `1. docker compose stop klarix\n2. Restore the SQLite database from the verified backup backups/${BACKUP}: docker run --rm --network none … db restore ${BACKUP} 20261201140742\n3. docker tag ghcr.io/sushiflux/klarix:klarix-rollback ghcr.io/sushiflux/klarix:nightly\n4. docker compose up -d klarix`,
    ],
    'update.check_failed': [
      'Die Update-Suche ist fehlgeschlagen: GitHub antwortet nicht (Zeitüberschreitung nach 10 Sekunden). Prüfe die Internetverbindung des Servers.',
      'The update check failed: GitHub does not answer (timeout after 10 seconds). Check the server\'s internet connection.',
      'GET https://api.github.com/repos/sushiflux/Klarix/releases -> timeout (10 s)',
    ],
  }
  const [d, e, details] = text[code]
  return { message: de() ? d : e, details }
}

const runError = (code: string) => ({ code, errorId: '9C41D0A7B2', ...errorText(code) })

function runOf(key: DemoStateKey): UpdateRun | null {
  switch (key) {
    case 'installing':
      return baseRun({ state: 'running', step: 'pull', stepIndex: 3, stepCount: 9, progress: 28, steps: stepList({ preflight: 'done', fetch_list: 'done', pull: 'running' }) })
    case 'restarting':
      return baseRun({ state: 'running', step: 'start_app', stepIndex: 7, stepCount: 9, progress: 66, appOffline: true, steps: stepList({ preflight: 'done', fetch_list: 'done', pull: 'done', stop_app: 'done', backup: 'done', backup_verify: 'done', start_app: 'running' }) })
    case 'succeeded':
      return baseRun({
        state: 'succeeded', progress: 100, finishedAt: iso(0.5), migrationsRan: true, backupFile: BACKUP,
        steps: stepList({ preflight: 'done', fetch_list: 'done', pull: 'done', stop_app: 'done', backup: 'done', backup_verify: 'done', start_app: 'done', health: 'done', cleanup: 'done' }),
      })
    case 'not-installed':
      return baseRun({ state: 'refused', step: 'preflight', stepIndex: 1, stepCount: 9, progress: 5, finishedAt: iso(0.5), steps: stepList({ preflight: 'failed' }), error: runError('updater.disk_space') })
    case 'rolled-back':
      return baseRun({
        state: 'rolled_back', step: 'rollback_health', progress: 100, finishedAt: iso(0.5), migrationsRan: true, databaseRestored: true, backupFile: BACKUP,
        steps: stepList({ preflight: 'done', fetch_list: 'done', pull: 'done', stop_app: 'done', backup: 'done', backup_verify: 'done', start_app: 'done', health: 'failed', rollback_database: 'done', rollback_image: 'done', rollback_health: 'done' }),
        error: runError('updater.health_timeout'),
      })
    case 'recovery-skipped':
      return baseRun({
        state: 'interrupted', step: 'start_app', stepIndex: 7, stepCount: 9, progress: 66, finishedAt: iso(0.5), backupFile: BACKUP,
        steps: stepList({ preflight: 'done', fetch_list: 'done', pull: 'done', stop_app: 'done', backup: 'done', backup_verify: 'done', start_app: 'running' }),
        error: runError('updater.recovery_skipped'),
      })
    case 'rollback-failed':
      return baseRun({
        state: 'rollback_failed', step: 'rollback_database', progress: 100, finishedAt: iso(0.5), migrationsRan: true, databaseRestored: false, backupFile: BACKUP,
        steps: stepList({ preflight: 'done', fetch_list: 'done', pull: 'done', stop_app: 'done', backup: 'done', backup_verify: 'done', start_app: 'done', health: 'failed', rollback_database: 'failed' }),
        error: runError('updater.rollback_failed'),
      })
    default:
      return null
  }
}

/** What a restart would lose, in the words of the mockup (invented). */
export const demoLostWork = (): string[] => (de()
  ? ['Der Entwurf der Buchung „Stromabschlag Dezember“ im Buchungsformular', 'Ungespeicherte Änderungen in der Kategorie „Freizeit“']
  : ['The draft of the booking “December electricity” in the booking form', 'Unsaved changes in the category “Leisure”'])

const desktopError = (code: string) => {
  const text: Record<string, [string, string, string]> = {
    'update.desktop.download_failed': [
      'Der Download ist fehlgeschlagen: GitHub hat die Verbindung nach 2 von 71 MB abgebrochen. Prüfe die Internetverbindung dieses PCs; der nächste Versuch läuft von selbst.',
      'The download failed: GitHub closed the connection after 2 of 71 MB. Check the internet connection of this PC; the next attempt runs by itself.',
      'GET https://github.com/sushiflux/Klarix/releases/download/v2026.12.13.0.91-nightly/Klarix-2026.12.13-alpha.0.91-nightly-full.nupkg -> connection reset',
    ],
    'update.desktop.checksum_failed': [
      'Die Prüfsumme des Pakets stimmt nicht mit der Prüfsumme im Feed überein. Das Paket wurde verworfen und nichts wurde installiert.',
      'The checksum of the package does not match the checksum in the feed. The package was discarded and nothing was installed.',
      'expected sha256 9c1e7b0d…4fa2\nactual   sha256 51aa03c4…e7d9\nfile: Klarix-2026.12.12-alpha.0.88-nightly-full.nupkg (74448896 bytes)',
    ],
  }
  const [d, e, details] = text[code]
  return { code, errorId: '9C41D0A7B2', message: de() ? d : e, details }
}

/** Status of the Windows program: platform windows-desktop, install mode desktop, the package state in `desktop`. */
function desktopStatus(desktop: NonNullable<UpdateStatus['desktop']>, noOffer = false): UpdateStatus {
  const offer = !noOffer && (desktop.state === 'idle' || desktop.state === 'failed' || desktop.state === 'downloading' || desktop.state === 'verifying' || desktop.state === 'ready' || desktop.state === 'scheduled')
  return status({
    platform: 'windows-desktop', command: null, image: undefined, imageTag: undefined,
    install: { mode: 'desktop' },
    desktop: { version: NEW, display: `${NEW} (α)`, channel: 'nightly', ...desktop },
    ...(offer ? {} : { status: 'disabled', disabledReason: noOffer ? 'dev' : undefined, updateAvailable: false, latest: undefined, checkedAt: undefined }),
  })
}

/** The inputs of one demo state. An unknown key (and "gallery") shows "available". */
export function demoInputs(key: string): DemoInputs {
  const k: DemoStateKey = (DEMO_STATE_KEYS as readonly string[]).includes(key) ? (key as DemoStateKey) : 'available'
  const run = runOf(k)
  const out: DemoInputs = { status: status(), run, checking: false, requestError: null, connectionLost: false, restartSeconds: 0 }
  switch (k) {
    case 'unknown': out.status = status({ status: 'never', updateAvailable: false, latest: undefined, checkedAt: undefined }); break
    case 'dev': out.status = status({ status: 'disabled', disabledReason: 'dev', updateAvailable: false, latest: undefined, checkedAt: undefined, install: { mode: 'none' } }); break
    case 'checking': out.checking = true; break
    case 'up-to-date': out.status = upToDate(); break
    case 'available-manual': out.status = status({ install: { mode: 'manual', updater: { present: false, protocolOk: false, ready: false } } }); break
    case 'updater-denied': out.status = status({ install: { mode: 'manual', updater: { present: false, protocolOk: false, ready: false, problem: 'access_denied' } } }); break
    case 'available-unraid': out.status = status({ platform: 'unraid', command: null, install: { mode: 'platform' } }); break
    case 'desktop-available': out.status = desktopStatus({ state: 'idle', bytesTotal: DESKTOP_BYTES }); break
    case 'desktop-downloading': out.status = desktopStatus({ state: 'downloading', version: NEW, percent: 42, bytesTotal: DESKTOP_BYTES }); break
    case 'desktop-verifying': out.status = desktopStatus({ state: 'verifying', version: NEW, percent: 100, bytesTotal: DESKTOP_BYTES }); break
    case 'desktop-ready': out.status = desktopStatus({ state: 'ready', version: NEW, bytesTotal: DESKTOP_BYTES }); out.lostWork = demoLostWork(); break
    case 'desktop-ready-newer-failed':
      out.status = desktopStatus({ state: 'ready', version: NEW, bytesTotal: DESKTOP_BYTES, newerFailed: { version: NEWER, display: `${NEWER} (α)`, error: desktopError('update.desktop.download_failed') } })
      out.lostWork = demoLostWork()
      break
    case 'desktop-scheduled': out.status = desktopStatus({ state: 'scheduled', version: NEW, bytesTotal: DESKTOP_BYTES }); break
    case 'desktop-failed': out.status = desktopStatus({ state: 'failed', version: NEW, bytesTotal: DESKTOP_BYTES, error: desktopError('update.desktop.checksum_failed') }); break
    case 'desktop-unsupported-dev': out.status = desktopStatus({ state: 'unsupported', unsupportedReason: 'dev' }, true); break
    case 'desktop-unsupported-installed': out.status = desktopStatus({ state: 'unsupported', unsupportedReason: 'not-installed' }, true); break
    case 'installing': out.status = status({ install: { mode: 'one_click', updater: { present: true, version: NEW, protocolOk: true, ready: true }, run: run! } }); break
    case 'restarting': out.status = status({ install: { mode: 'one_click', updater: { present: true, version: NEW, protocolOk: true, ready: true }, run: run! } }); out.connectionLost = true; out.restartSeconds = 48; break
    case 'succeeded': out.status = { ...upToDate(), currentVersion: NEW, currentDisplay: `${NEW} (α)`, install: { mode: 'one_click', run: run! } }; break
    case 'check-failed': out.requestError = runError('update.check_failed'); break
    case 'not-installed': case 'rolled-back': case 'recovery-skipped': case 'rollback-failed': out.status = status({ install: { mode: 'one_click', updater: { present: true, version: NEW, protocolOk: true, ready: true }, run: run! } }); break
    default: break
  }
  return out
}

export interface DemoStep {
  /** Milliseconds after the click. */
  delay: number
  inputs: DemoInputs
}

/** "Nach Updates suchen" in the demo: the spinner for a moment, then "up to date". */
export const demoCheckScript = (): DemoStep[] => [{ delay: 0, inputs: demoInputs('checking') }, { delay: 1600, inputs: demoInputs('up-to-date') }]

/** "Erneut versuchen" in the demo: the download runs again and ends ready. */
export const demoRetryScript = (): DemoStep[] => [
  { delay: 0, inputs: demoInputs('desktop-downloading') },
  { delay: 2600, inputs: demoInputs('desktop-verifying') },
  { delay: 4200, inputs: demoInputs('desktop-ready') },
]

/** "Aktualisieren" in the demo: installing, restarting, succeeded. */
export const demoInstallScript = (): DemoStep[] => [
  { delay: 0, inputs: demoInputs('installing') },
  { delay: 2600, inputs: demoInputs('restarting') },
  { delay: 5600, inputs: demoInputs('succeeded') },
]
