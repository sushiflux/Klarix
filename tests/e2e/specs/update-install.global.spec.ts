// One-click update against the REAL backend, without an updater and without Docker: the situations the app can be in on a Docker host (platform,
// heartbeat of the updater in the shared folder, release feed) are produced by files, the answers of the API and the pages are asserted.
// Changes instance-wide state (the platform the backend detects, the folder shared with the updater, the release feed), so it runs alone in the
// instance phase, in file order, and puts everything back at the end. The real end-to-end update (updater, registry, new image) is the job of
// tests/update-e2e; here the updater is played by the spec: it writes updater.json and status.json and never claims a request.
import { existsSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs'
import { createHash, randomUUID } from 'node:crypto'
import { ADMIN, API_URL, UPDATE_DIR } from '../scripts/config.ts'
import { ApiClient, nextClientIp } from '../support/api.ts'
import { expect, test } from '../support/test.ts'
import {
  clearUpdateDir, emptyFeed, publishRelease, readRequest, requestFile, setPlatform, timestamp, writeHeartbeat, writeRunLog, writeStatus,
} from '../support/update.ts'

test.describe.configure({ mode: 'serial' })

const RUNNING = 'v2026.11.12'
const OFFER = 'v2026.12.40'
const NOTES = [
  '## English', '', '### Accounts', '- ✨ **New:** Invented entry for the end-to-end test.', '',
  '## Deutsch', '', '### Konten', '- ✨ **Neu:** Erfundener Eintrag für den End-to-End-Test.', '',
].join('\n')
const UUID_V4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/

async function adminClient(): Promise<{ admin: ApiClient; userId: number }> {
  const admin = new ApiClient(nextClientIp(1))
  const session = await admin.login(ADMIN.username, ADMIN.password)
  return { admin, userId: session.data.userId }
}

/** The state the server is in: platform, heartbeat (null = none), offer (false = the feed offers nothing). The server's own cache is flushed first. */
async function arrange(admin: ApiClient, options: { platform: 'docker' | 'unraid'; heartbeat?: Parameters<typeof writeHeartbeat>[0] | null; offer?: boolean }) {
  clearUpdateDir()
  if (options.heartbeat !== null && options.heartbeat !== undefined) writeHeartbeat(options.heartbeat)
  if (options.offer) publishRelease(OFFER, NOTES)
  else emptyFeed()
  await setPlatform(admin, options.platform)
  await admin.ok('POST', '/app-settings/flush-cache')
  if (options.offer) {
    const checked = await admin.ok('POST', '/updates/check')
    expect(checked.status, 'the invented release is offered').toBe('update_available')
  }
}

const activityRows = async (admin: ApiClient, action: string) =>
  (await admin.ok<{ items: { action: string; category: string; username: string; detail: string | null; userId: number | null }[] }>('GET', `/activity-log?action=${action}&pageSize=50`)).items

test.afterAll(async () => {
  // Everything back to what the rest of the suite expects: no updater, no offer, the platform of this machine
  const { admin } = await adminClient()
  clearUpdateDir()
  emptyFeed()
  await setPlatform(admin, 'default')
  await expect.poll(async () => (await admin.call('GET', '/updates')).body?.platform, { message: 'the backend is back on its own platform' }).not.toBe('docker')
  await admin.ok('POST', '/app-settings/flush-cache')
})

test.describe('the platform and the updater decide how an update is installed', () => {
  test('Unraid owns the update: mode "platform", no updater block, install refused with update.platform_manual', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'unraid', heartbeat: { } })
    const status = (await admin.call('GET', '/updates')).body
    expect(status.platform).toBe('unraid')
    expect(status.install).toEqual({ mode: 'platform' })
    const headers = await admin.withStepUp(ADMIN.password)
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status).toBe(409)
    expect(answer.body.code).toBe('update.platform_manual')
  })

  test('Docker without an updater: mode "manual" with the compose command; install refused with update.updater_unavailable', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: null, offer: true })
    const status = (await admin.call('GET', '/updates')).body
    expect(status.platform).toBe('docker')
    expect(status.command).toBe('docker compose pull && docker compose up -d')
    expect(status.install.mode).toBe('manual')
    expect(status.install.updater).toEqual({ present: false, protocolOk: false, ready: false })
    expect(status.latest.version).toBe(OFFER)

    const headers = await admin.withStepUp(ADMIN.password)
    const de = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(de.status).toBe(409)
    expect(de.body.code).toBe('update.updater_unavailable')
    expect(de.body.message).toContain('Der Updater antwortet nicht')
    expect(de.body.message).toContain('90 Sekunden')
    const en = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, { ...headers, 'Accept-Language': 'en' })
    expect(en.body.message).toContain('The updater is not responding')
    // nothing was written
    expect(existsSync(requestFile())).toBe(false)
  })

  test('a heartbeat older than 90 seconds, or one nobody can read, counts as no updater', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: { ageSeconds: 100 }, offer: true })
    expect((await admin.call('GET', '/updates')).body.install).toMatchObject({ mode: 'manual', updater: { present: false } })

    // 80 seconds old is still alive
    writeHeartbeat({ ageSeconds: 80 })
    expect((await admin.call('GET', '/updates')).body.install).toMatchObject({ mode: 'one_click', updater: { present: true, ready: true } })

    // not JSON, then JSON with a member that does not belong: the app does not trust it and does not fail
    for (const text of ['{ this is not json', JSON.stringify({ schema: 1, protocol: 1, extra: true })]) {
      writeFileSync(`${UPDATE_DIR}/updater.json`, text)
      const answer = await admin.call('GET', '/updates')
      expect(answer.status, text).toBe(200)
      expect(answer.body.install, text).toMatchObject({ mode: 'manual', updater: { present: false } })
    }
  })

  test('an updater that is not ready: mode "manual" with its code, install refused with the reason', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: { ready: false, notReadyCode: 'updater.docker_unreachable' }, offer: true })
    const status = (await admin.call('GET', '/updates')).body
    expect(status.install.mode).toBe('manual')
    expect(status.install.updater).toMatchObject({ present: true, protocolOk: true, ready: false, notReadyCode: 'updater.docker_unreachable' })
    const headers = await admin.withStepUp(ADMIN.password)
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status).toBe(409)
    expect(answer.body.code).toBe('update.updater_unavailable')
    expect(answer.body.message).toMatch(/^Der Updater ist nicht bereit: .*Docker/)
  })

  test('an updater of another protocol must be updated first: 409 update.updater_outdated naming its version', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: { protocol: 2, version: 'v2026.12.99' }, offer: true })
    const status = (await admin.call('GET', '/updates')).body
    expect(status.install.mode).toBe('manual')
    expect(status.install.updater).toMatchObject({ present: true, protocolOk: false, ready: false })
    const headers = await admin.withStepUp(ADMIN.password)
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status).toBe(409)
    expect(answer.body.code).toBe('update.updater_outdated')
    expect(answer.body.message).toContain('v2026.12.99')
    expect(answer.body.message).toContain('docker compose pull updater')
  })

  test('a ready updater makes it "one click"; without a current offer the install is refused (update.not_available)', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: false })
    const status = (await admin.call('GET', '/updates')).body
    expect(status.install.mode).toBe('one_click')
    expect(status.install.updater).toMatchObject({ present: true, version: 'v2026.12.12.0.88', protocolOk: true, ready: true })
    const headers = await admin.withStepUp(ADMIN.password)
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status).toBe(409)
    expect(answer.body.code).toBe('update.not_available')
    expect(answer.body.message).toBe('Es liegt kein aktuelles Update vor. Suche zuerst erneut nach Updates.')
  })

  test('with an offer: the check carries the entries of the notes; a target that is not the offer is refused (update.target_mismatch)', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: true })
    const status = (await admin.call('GET', '/updates')).body
    expect(status.status).toBe('update_available')
    expect(status.updateAvailable).toBe(true)
    expect(status.latest).toMatchObject({ tag: OFFER, version: OFFER, channel: 'release' })
    expect(status.latest.url).toBe(`https://github.com/sushiflux/Klarix/releases/tag/${OFFER}`)
    expect(status.latest.entries).toHaveLength(1)
    expect(status.latest.entries[0].version).toBe(OFFER)
    expect(JSON.stringify(status.latest.entries[0].content.de)).toContain('Erfundener Eintrag für den End-to-End-Test.')
    expect(JSON.stringify(status.latest.entries[0].content.en)).toContain('Invented entry for the end-to-end test.')

    const headers = await admin.withStepUp(ADMIN.password)
    const wrong = await admin.call('POST', '/updates/install', { targetVersion: 'v2026.12.41' }, headers)
    expect(wrong.status).toBe(409)
    expect(wrong.body.code).toBe('update.target_mismatch')
    expect(wrong.body.message).toBe(`Die gewählte Version (v2026.12.41) ist nicht mehr das aktuelle Angebot (${OFFER}). Suche erneut nach Updates.`)
    expect(existsSync(requestFile())).toBe(false)
  })
})

test.describe('what the updater reports is what the app shows', () => {
  test('a run that was rolled back: the API turns code and params into text in the request language, the log is served, the row is written once', async () => {
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: false })
    const runId = randomUUID()
    const rowsBefore = (await activityRows(admin, 'UpdateRolledBack')).length
    const now = Date.now()
    const iso = (secondsAgo: number) => new Date(now - secondsAgo * 1000).toISOString().replace(/\.\d{3}Z$/, 'Z')
    writeStatus({
      runId, state: 'rolled_back', step: 'rollback_health', stepIndex: 12, stepCount: 12, progress: 100,
      steps: [
        { id: 'preflight', state: 'done', startedAt: iso(110), endedAt: iso(105) },
        { id: 'health', state: 'failed', startedAt: iso(60), endedAt: iso(10) },
        { id: 'rollback_database', state: 'done', startedAt: iso(9), endedAt: iso(6) },
      ],
      fromVersion: RUNNING, targetVersion: OFFER, migrationsRan: true, databaseRestored: true,
      backupFile: 'klarix-2026.11.12-to-2026.12.40-20261201-140512.dump', finishedAt: iso(2),
      error: { code: 'updater.health_timeout', params: ['300'], detail: 'step: health (8/9)\nlast line: GET /api/health -> timeout (300 s)', logFile: 'run.log' },
    })
    writeRunLog(runId, 'preflight ok\nhealth: timeout after 300 s\nrollback done\n')

    const de = await admin.call('GET', '/updates/run')
    expect(de.status).toBe(200)
    expect(de.body).toMatchObject({ runId, state: 'rolled_back', fromVersion: RUNNING, targetVersion: OFFER, migrationsRan: true, databaseRestored: true, progress: 100 })
    expect(de.body.error.code).toBe('updater.health_timeout')
    expect(de.body.error.message).toContain('300')
    expect(de.body.error.details).toContain('last line: GET /api/health -> timeout (300 s)')
    // the error id is the one the server log names: first 10 hex characters of the SHA-256 of "update-run:<runId>"
    expect(de.body.error.errorId).toBe(createHash('sha256').update(`update-run:${runId}`).digest('hex').slice(0, 10).toUpperCase())
    const en = await admin.call('GET', '/updates/run', undefined, { 'Accept-Language': 'en' })
    expect(en.body.error.message).not.toBe(de.body.error.message)
    expect(en.body.error.message).toContain('300')

    // the same run is part of the status, so every window shows it
    expect((await admin.call('GET', '/updates')).body.install.run).toMatchObject({ runId, state: 'rolled_back' })

    // the log as plain text, complete, not cached
    const log = await fetch(`${API_URL}/api/updates/run/${runId}/log`, { headers: { authorization: `Bearer ${admin.token}`, 'x-e2e-client-ip': admin.ip } })
    expect(log.status).toBe(200)
    expect(log.headers.get('content-type')).toContain('text/plain')
    expect(log.headers.get('cache-control')).toContain('no-store')
    expect(await log.text()).toBe('preflight ok\nhealth: timeout after 300 s\nrollback done\n')

    // the activity log gets exactly one row for the run (the app writes it by itself within seconds), in German, in the error category
    await expect.poll(async () => (await activityRows(admin, 'UpdateRolledBack')).length, { timeout: 30_000, intervals: [1_000] }).toBe(rowsBefore + 1)
    const [row] = await activityRows(admin, 'UpdateRolledBack')
    expect(row.category).toBe('Error')
    expect(row.detail).toBe(`${OFFER} fehlgeschlagen (updater.health_timeout), ${RUNNING} wiederhergestellt, Migrationen gelaufen: ja`)
    // looking again does not write it again
    await admin.call('GET', '/updates/run')
    await admin.call('GET', '/updates')
    expect((await activityRows(admin, 'UpdateRolledBack')).length).toBe(rowsBefore + 1)
  })

  test('the pages show that run: the "i" with the warning triangle, the slot, the window with the complete message and the log', async ({ page, asAdmin }) => {
    const { admin } = await adminClient()
    // the run of the test before is still the last one (status.json stays), the updater is ready, nothing is on offer
    writeHeartbeat()
    await admin.ok('POST', '/app-settings/flush-cache')
    await setPlatform(admin, 'docker')
    await asAdmin('/profile?tab=help')

    const slot = page.locator('.cl-update-slot')
    await expect(slot).toHaveAttribute('data-state', 'rolled-back')
    await expect(page.locator('[data-hint="info"]')).toHaveAttribute('data-mark', 'warn')
    await expect(page.locator('[data-hint="info"]')).toHaveAttribute('aria-label', 'Info · Update fehlgeschlagen, alte Version wiederhergestellt')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText(`Update fehlgeschlagen · ${RUNNING} läuft wieder`)

    await slot.locator('[data-act="main"]').click()
    const window = page.getByRole('dialog', { name: 'Update fehlgeschlagen' })
    await expect(window).toBeVisible()
    const notice = window.locator('.cl-notice--error')
    await expect(notice).toContainText('updater.health_timeout')
    await expect(notice.locator('.cl-notice-message')).toContainText('300')
    // the failed run's log joins the copied report (the exact steps of a failed rollback are in it)
    await notice.getByRole('button', { name: 'Details anzeigen' }).click()
    await expect(notice).toContainText('last line: GET /api/health -> timeout (300 s)')
    await expect(notice).toContainText('health: timeout after 300 s')
    await expect(notice).toContainText('Sicherung: klarix-2026.11.12-to-2026.12.40-20261201-140512.dump')
    await expect(window.getByRole('button', { name: 'Erneut versuchen' })).toBeVisible()
  })

  test('a successful run: shown as "Aktualisiert auf …" until a check looks at it; the row UpdateSucceeded is written once', async ({ page, asAdmin }) => {
    const { admin } = await adminClient()
    const runId = randomUUID()
    const iso = (secondsAgo: number) => new Date(Date.now() - secondsAgo * 1000).toISOString().replace(/\.\d{3}Z$/, 'Z')
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: false })
    const rowsBefore = (await activityRows(admin, 'UpdateSucceeded')).length
    writeStatus({
      runId, state: 'succeeded', step: 'cleanup', stepIndex: 9, stepCount: 9, progress: 100,
      steps: [{ id: 'preflight', state: 'done' }, { id: 'cleanup', state: 'done' }],
      // the app already runs the target version in the real flow; here it is the version of the stack, so "succeeded" counts only for a target that equals it
      fromVersion: 'v2026.11.1', targetVersion: RUNNING, migrationsRan: false,
      backupFile: 'klarix-2026.11.1-to-2026.11.12-20261201-120000.dump', startedAt: iso(100), finishedAt: iso(30),
    })
    await expect.poll(async () => (await activityRows(admin, 'UpdateSucceeded')).length, { timeout: 30_000, intervals: [1_000] }).toBe(rowsBefore + 1)
    const [row] = await activityRows(admin, 'UpdateSucceeded')
    expect(row.category).toBe('Admin')
    expect(row.detail).toBe('v2026.11.1 → v2026.11.12, Dauer 1:10, Sicherung klarix-2026.11.1-to-2026.11.12-20261201-120000.dump')

    await asAdmin('/profile?tab=help')
    const slot = page.locator('.cl-update-slot')
    await expect(slot).toHaveAttribute('data-state', 'succeeded')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText(`Aktualisiert auf ${RUNNING}`)
    await expect(slot.locator('.cl-update-slot-dt')).toContainText('Sicherung klarix-2026.11.1-to-2026.11.12-20261201-120000.dump')
    await expect(page.locator('[data-hint="info"]')).toHaveAttribute('data-mark', 'plain')
    // a successful check looks at the result: the slot goes back to "up to date" and stays there after F5
    await slot.locator('[data-act="check"]').click()
    await expect(slot).toHaveAttribute('data-state', 'up-to-date')
    await page.reload()
    await expect(slot).toHaveAttribute('data-state', 'up-to-date')
    expect((await activityRows(admin, 'UpdateSucceeded')).length, 'the row is written once').toBe(rowsBefore + 1)
  })
})

/** The updater plays its part: it takes request.json away and writes the status of the run. */
function updaterClaims(runId: string, over: Record<string, unknown> = {}) {
  rmSync(requestFile(), { force: true })
  writeStatus({ runId, state: 'running', fromVersion: RUNNING, targetVersion: OFFER, ...over })
}

/** The updater refuses in its pre-flight; the app sees the status with the run id of its request, so it no longer counts the request as waiting. */
async function updaterRefuses(admin: ApiClient, runId: string) {
  updaterClaims(runId, {
    state: 'refused', step: 'preflight', stepIndex: 1, stepCount: 9, progress: 5, steps: [{ id: 'preflight', state: 'failed' }],
    finishedAt: timestamp(), error: { code: 'updater.disk_space', params: ['3600', '2400', 'backups'] },
  })
  expect((await admin.call('GET', '/updates/run')).body.state).toBe('refused')
}

test.describe('the install request', () => {
  test('202 with a run id; the request file has the contract layout, mode 600 and nothing else in the folder; the second call is busy', async () => {
    const { admin, userId } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: true })
    const before = (await activityRows(admin, 'UpdateRequested')).length
    const headers = await admin.withStepUp(ADMIN.password)

    const started = Date.now()
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status, JSON.stringify(answer.body)).toBe(202)
    expect(answer.body).toEqual({ runId: expect.stringMatching(UUID_V4) })
    const runId = answer.body.runId as string

    // the request.json of UpdateProtocol: exactly these members, at most 4 KB, our ids and versions
    const request = readRequest()
    expect(request, 'request.json exists').not.toBeNull()
    expect(Object.keys(request!.json).sort()).toEqual(['action', 'fromVersion', 'id', 'requestedAt', 'requestedBy', 'schema', 'targetChannel', 'targetVersion'])
    expect(request!.json).toMatchObject({ schema: 1, id: runId, action: 'update', fromVersion: RUNNING, targetVersion: OFFER, targetChannel: 'release' })
    expect(request!.json.requestedBy).toEqual({ userId, userName: ADMIN.username })
    expect(request!.json.requestedAt).toMatch(/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/)
    expect(Math.abs(Date.parse(request!.json.requestedAt) - started), 'the request is dated now').toBeLessThan(30_000)
    expect(request!.text.length).toBeLessThanOrEqual(4096)
    // only readable and writable for the app's own user (Windows has no such mode)
    if (process.platform !== 'win32') expect(statSync(requestFile()).mode & 0o777).toBe(0o600)
    // written atomically: no temp file stays behind, and nothing but the heartbeat and the request is in the folder
    expect(readdirSync(UPDATE_DIR).sort()).toEqual(['request.json', 'updater.json'])

    // until the updater claims it the run is "queued", in the run endpoint and in the status
    const run = (await admin.call('GET', '/updates/run')).body
    expect(run).toMatchObject({ runId, state: 'queued', fromVersion: RUNNING, targetVersion: OFFER, progress: 0, requestedBy: { userId, userName: ADMIN.username } })
    expect((await admin.call('GET', '/updates')).body.install.run).toMatchObject({ runId, state: 'queued' })

    // a second request while one waits: 409 update.busy, and the file of the first stays as it is
    const second = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(second.status).toBe(409)
    expect(second.body.code).toBe('update.busy')
    expect(second.body.message).toBe('Ein Update läuft bereits oder wartet auf den Updater.')
    expect(readRequest()!.text).toBe(request!.text)

    // the audit row of the request: written once, before the file, in the admin category, naming who and what
    const rows = await activityRows(admin, 'UpdateRequested')
    expect(rows.length).toBe(before + 1)
    expect(rows[0]).toMatchObject({ action: 'UpdateRequested', category: 'Admin', username: ADMIN.username, userId, detail: `${RUNNING} → ${OFFER} (Kanal release)` })

    // the updater answers (it refuses): the run is over, the next request may come
    await updaterRefuses(admin, runId)
    const run2 = (await admin.call('GET', '/updates/run')).body
    expect(run2.error.code).toBe('updater.disk_space')
    expect(run2.error.message).toBe('Zu wenig Platz im Sicherungsordner: 3600 MB nötig, 2400 MB frei. Schaffe dort Platz und versuche es erneut. Es wurde nichts verändert.')
    const third = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(third.status, 'after the run ended a new request is accepted').toBe(202)
    await updaterRefuses(admin, third.body.runId)
  })

  test('the pages follow the run of the updater: waiting, installing with the percent, restarting, rolled back', async ({ page, asAdmin }) => {
    test.setTimeout(90_000)
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: true })
    const headers = await admin.withStepUp(ADMIN.password)
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status).toBe(202)
    const runId = answer.body.runId as string

    await asAdmin('/profile?tab=help')
    const slot = page.locator('.cl-update-slot')
    const info = page.locator('[data-hint="info"]')
    await expect(slot).toHaveAttribute('data-state', 'installing')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText('Update wird installiert · wartet auf den Updater')
    await expect(info).toHaveAttribute('data-mark', 'ring-dot')
    await expect(info).toHaveAttribute('aria-label', 'Info · Update wird installiert 0 %')
    // nobody checks for updates while one is going on
    await expect(slot.locator('[data-act="check"]')).toHaveAttribute('aria-disabled', 'true')
    await expect(slot.locator('[data-act="main"]')).toHaveText('Fortschritt anzeigen')

    // the updater takes the request and pulls the image (28 %)
    updaterClaims(runId, {
      step: 'pull', stepIndex: 3, stepCount: 9, progress: 28,
      steps: [{ id: 'preflight', state: 'done' }, { id: 'fetch_list', state: 'done' }, { id: 'pull', state: 'running' }],
    })
    await expect(slot.locator('.cl-update-slot-st')).toHaveText(/^Update wird installiert · Schritt \d+ von \d+: Image laden$/)
    await expect(info).toHaveAttribute('aria-label', 'Info · Update wird installiert 28 %')
    await expect(slot.getByRole('progressbar')).toHaveAttribute('aria-valuenow', '28')
    await expect(slot.locator('.cl-update-pct')).toHaveText('28 %')

    // the app is stopped: "restarting", the ring turns
    updaterClaims(runId, {
      step: 'stop_app', stepIndex: 4, stepCount: 9, progress: 40, appOffline: true,
      steps: [{ id: 'preflight', state: 'done' }, { id: 'pull', state: 'done' }, { id: 'stop_app', state: 'running' }],
    })
    await expect(slot).toHaveAttribute('data-state', 'restarting')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText('Klarix wird neu gestartet …')
    await expect(info).toHaveAttribute('data-mark', 'ring-spin-dot')
    await expect(info).toHaveAttribute('aria-label', 'Info · Klarix startet neu')

    // the new version did not become healthy: the old one is back, with its data
    updaterClaims(runId, {
      state: 'rolled_back', step: 'rollback_health', stepIndex: 12, stepCount: 12, progress: 100, appOffline: false, migrationsRan: true, databaseRestored: true,
      steps: [{ id: 'preflight', state: 'done' }, { id: 'health', state: 'failed' }, { id: 'rollback_database', state: 'done' }],
      finishedAt: timestamp(), error: { code: 'updater.health_timeout', params: ['300'] },
    })
    await expect(slot).toHaveAttribute('data-state', 'rolled-back')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText(`Update fehlgeschlagen · ${RUNNING} läuft wieder`)
    await expect(info).toHaveAttribute('data-mark', 'warn')
    // the rolled-back run is the last one; a new request is possible at once
    expect((await admin.call('GET', '/updates/run')).body.state).toBe('rolled_back')
  })

  test('the whole way in the page: slot, window, own confirm dialog, step-up with the password, run is queued', async ({ page, asAdmin }) => {
    test.setTimeout(90_000)
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: true })
    const before = (await activityRows(admin, 'UpdateRequested')).length
    await asAdmin('/profile?tab=help')
    const slot = page.locator('.cl-update-slot')
    await expect(slot).toHaveAttribute('data-state', 'available')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText(`Update verfügbar · ${OFFER}`)
    await expect(page.locator('[data-hint="info"]')).toHaveAttribute('aria-label', 'Info · Update verfügbar')

    await slot.locator('[data-act="main"]').click()
    const window = page.getByRole('dialog', { name: 'Update verfügbar' })
    await expect(window).toBeVisible()
    await expect(window).toContainText(OFFER)
    await expect(window).toContainText('Erfundener Eintrag für den End-to-End-Test.')
    // the install button: confirm first ("Abbrechen" does nothing), then the password, then the request
    await window.getByRole('button', { name: 'Aktualisieren', exact: true }).click()
    const confirm = page.getByRole('alertdialog', { name: 'Klarix jetzt aktualisieren?' })
    await expect(confirm).toBeVisible()
    await confirm.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(confirm).toBeHidden()
    expect(existsSync(requestFile()), 'cancelling asks nothing').toBe(false)

    await window.getByRole('button', { name: 'Aktualisieren', exact: true }).click()
    await page.getByRole('alertdialog', { name: 'Klarix jetzt aktualisieren?' }).getByRole('button', { name: 'Aktualisieren', exact: true }).click()
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()

    await expect(page.getByRole('dialog', { name: 'Update wird installiert' })).toBeVisible()
    await expect(slot).toHaveAttribute('data-state', 'installing')
    expect(existsSync(requestFile()), 'the request is in the shared folder').toBe(true)
    const request = readRequest()!.json
    expect(request).toMatchObject({ fromVersion: RUNNING, targetVersion: OFFER, action: 'update' })
    expect((await admin.call('GET', '/updates/run')).body.runId).toBe(request.id)
    expect((await activityRows(admin, 'UpdateRequested')).length).toBe(before + 1)
    await updaterRefuses(admin, request.id)
  })

  test('the updater never comes: after 60 seconds the request is withdrawn, the pages show the failure with the complete message, a new attempt works', async ({ page, asAdmin }) => {
    // 60 seconds is the contract: the app withdraws a request the updater did not claim; the wait below is for that, nothing else
    test.setTimeout(180_000)
    const { admin } = await adminClient()
    await arrange(admin, { platform: 'docker', heartbeat: {}, offer: true })
    const notResponding = async () => (await activityRows(admin, 'UpdateFailed')).filter((r) => r.detail?.startsWith('update.updater_not_responding')).length
    const failedBefore = await notResponding()
    const headers = await admin.withStepUp(ADMIN.password)
    const answer = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, headers)
    expect(answer.status).toBe(202)
    const runId = answer.body.runId as string

    await asAdmin('/profile?tab=help')
    const slot = page.locator('.cl-update-slot')
    await expect(slot).toHaveAttribute('data-state', 'installing')
    await expect(slot.locator('.cl-update-slot-st')).toHaveText('Update wird installiert · wartet auf den Updater')

    await expect(slot).toHaveAttribute('data-state', 'not-installed', { timeout: 100_000 })
    await expect(slot.locator('.cl-update-slot-st')).toHaveText('Update nicht installiert · update.updater_not_responding')
    await expect(page.locator('[data-hint="info"]')).toHaveAttribute('data-mark', 'warn')
    expect(existsSync(requestFile()), 'the withdrawn request is gone').toBe(false)
    const run = (await admin.call('GET', '/updates/run')).body
    expect(run).toMatchObject({ runId, state: 'failed' })
    expect(run.error.code).toBe('update.updater_not_responding')
    expect(run.error.message).toBe('Der Updater hat die Anfrage nicht innerhalb von 60 Sekunden übernommen. Prüfe mit `docker compose logs updater`.')

    await slot.locator('[data-act="main"]').click()
    const window = page.getByRole('dialog', { name: 'Update nicht installiert' })
    await expect(window).toBeVisible()
    await expect(window.locator('.cl-notice-message')).toHaveText(run.error.message)
    await expect(window.getByRole('button', { name: 'Kopieren' })).toBeVisible()

    expect(await notResponding(), 'one new row for the withdrawn request').toBe(failedBefore + 1)
    expect((await activityRows(admin, 'UpdateFailed'))[0]).toMatchObject({ category: 'Error', detail: 'update.updater_not_responding, nichts verändert' })

    // "Erneut versuchen" checks again and brings the offer back into the window
    await window.getByRole('button', { name: 'Erneut versuchen' }).click()
    await expect(page.getByRole('dialog', { name: 'Update verfügbar' })).toBeVisible()
    await expect(slot).toHaveAttribute('data-state', 'available')
    // and a new request is accepted right away
    writeHeartbeat()
    const again = await admin.call('POST', '/updates/install', { targetVersion: OFFER }, await admin.withStepUp(ADMIN.password))
    expect(again.status).toBe(202)
    await updaterRefuses(admin, again.body.runId)
  })
})

