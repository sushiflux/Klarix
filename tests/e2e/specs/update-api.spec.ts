// The update API against the real backend of the suite (no updater, no Docker): who may call what (401 / 403 for a user, 403 without the step-up and
// without the CSRF header), what a bad body gets (400 with the field, 413), the answer on a platform that does not install by itself (409
// update.platform_manual, in German and English), and the run endpoints without any run.
// What needs the platform "docker", a heartbeat of the updater and an offer lives in update-install.global.spec.ts (it changes instance-wide state).
import { ADMIN } from '../scripts/config.ts'
import { ApiClient } from '../support/api.ts'
import { expect, test } from '../support/test.ts'

const BODY = { targetVersion: 'v2026.12.40' }

async function adminOf(clientIp: string): Promise<ApiClient> {
  const admin = new ApiClient(clientIp)
  await admin.login(ADMIN.username, ADMIN.password)
  return admin
}

test.describe('update API: who may call what', () => {
  test('without a sign-in everything answers 401', async ({ api }) => {
    for (const [method, path, body] of [
      ['GET', '/updates', undefined],
      ['POST', '/updates/check', undefined],
      ['POST', '/updates/install', BODY],
      ['GET', '/updates/run', undefined],
      ['GET', '/updates/run/3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11/log', undefined],
    ] as const) {
      const answer = await api.call(method, path, body)
      expect(answer.status, `${method} ${path}`).toBe(401)
      expect(answer.body.code, `${method} ${path}`).toBe('auth.unauthenticated')
    }
  })

  test('a normal user gets 403 auth.admin_required from every update endpoint', async ({ api, newUser }) => {
    const user = await newUser()
    await api.login(user.username, user.password)
    for (const [method, path, body] of [
      ['GET', '/updates', undefined],
      ['POST', '/updates/check', undefined],
      ['POST', '/updates/install', BODY],
      ['GET', '/updates/run', undefined],
      ['GET', '/updates/run/3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11/log', undefined],
    ] as const) {
      const answer = await api.call(method, path, body)
      expect(answer.status, `${method} ${path}`).toBe(403)
      expect(answer.body.code, `${method} ${path}`).toBe('auth.admin_required')
      expect(answer.body.message).toBe('Diese Funktion ist Administratoren vorbehalten.')
    }
  })

  test('install: 403 without the CSRF header, 403 without the step-up, in this order', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const noHeader = await admin.call('POST', '/updates/install', BODY, { 'X-Klarix-Request': '' })
    expect(noHeader.status).toBe(403)
    expect(noHeader.body.code).toBe('csrf_header_missing')
    expect(noHeader.body.message).toContain('X-Klarix-Request')

    const noStepUp = await admin.call('POST', '/updates/install', BODY)
    expect(noStepUp.status).toBe(403)
    expect(noStepUp.body.code).toBe('auth.step_up_required')

    // a step-up token that is not one
    const forged = await admin.call('POST', '/updates/install', BODY, { 'X-Klarix-StepUp': 'x'.repeat(40) })
    expect(forged.status).toBe(403)
    expect(forged.body.code).toBe('auth.step_up_required')
  })

  test('the check needs the CSRF header like every POST', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const noHeader = await admin.call('POST', '/updates/check', undefined, { 'X-Klarix-Request': '' })
    expect(noHeader.status).toBe(403)
    expect(noHeader.body.code).toBe('csrf_header_missing')
  })
})

test.describe('update API: the answers', () => {
  test('GET /api/updates tells the status, the frequency, the platform and how the update is installed', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const status = (await admin.call('GET', '/updates')).body
    expect(['never', 'up_to_date', 'update_available', 'error']).toContain(status.status)
    expect(status.currentVersion).toBe('v2026.11.12')
    expect(status.checkChannel).toBe('release')
    expect(status.checkFrequency).toBe('start')
    expect(typeof status.checking).toBe('boolean')
    expect(['docker', 'unraid', 'windows', 'other']).toContain(status.platform)
    expect(['one_click', 'manual', 'platform', 'none']).toContain(status.install.mode)
    // the old switches are gone
    expect(status).not.toHaveProperty('disabledReason', 'switched_off')
  })

  test('a manual check always works and never needs the internet: the stack points it at its own empty release feed', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const checked = await admin.call('POST', '/updates/check')
    expect(checked.status).toBe(200)
    expect(checked.body.status).toBe('up_to_date')
    expect(checked.body.updateAvailable).toBe(false)
    expect(checked.body.latest).toBeUndefined()
    expect(checked.body.error).toBeUndefined()
  })

  test('install on a platform that does not install by itself: 409 update.platform_manual, in the language of the request', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const headers = await admin.withStepUp(ADMIN.password)
    const platform = (await admin.call('GET', '/updates')).body.platform
    const de = await admin.call('POST', '/updates/install', BODY, headers)
    const en = await admin.call('POST', '/updates/install', BODY, { ...headers, 'Accept-Language': 'en' })
    expect(de.status).toBe(409)
    expect(en.status).toBe(409)
    if (platform === 'docker') {
      // a machine that is itself a container (a CI runner in one) reaches the updater check instead; the platform decides which refusal is right
      expect(de.body.code).toBe('update.updater_unavailable')
      expect(en.body.code).toBe('update.updater_unavailable')
      return
    }
    expect(de.body.code).toBe('update.platform_manual')
    expect(de.body.message).toBe('Auf dieser Plattform wird das Update nicht von Klarix installiert. Folge den Schritten im Update-Fenster.')
    expect(en.body.code).toBe('update.platform_manual')
    expect(en.body.message).toBe('On this platform Klarix does not install the update itself. Follow the steps in the update window.')
    // the complete shape of every error: a code, a message, an id to find it in the log
    expect(de.body.errorId).toMatch(/^[0-9A-F]{10}$/)
  })

  // Every group of install calls has an address of its own: the endpoint is rate limited (10 per 5 minutes per address, shared with the step-up).
  test('a bad body: 400 with the field for what is not a version, and for a flag that is not a boolean', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const headers = await admin.withStepUp(ADMIN.password)
    const bad = async (body: unknown) => admin.call('POST', '/updates/install', body, headers)

    const empty = await bad({})
    expect(empty.status).toBe(400)
    expect(empty.body.code).toBe('validation_failed')
    expect(empty.body.fields.targetVersion).toBe('Die Zielversion muss eine Version wie v2026.12.3 oder v2026.12.12.0.88 sein.')

    // what a version may be: no path, no shell characters, no tag suffix, no leading zeros, no spaces
    for (const target of ['../etc', 'v2026.12.3; rm -rf /', 'v2026.12.3-nightly', 'v2026.12.03', 'v2026.13.1', ' v2026.12.3']) {
      const answer = await bad({ targetVersion: target })
      expect(answer.status, JSON.stringify(target)).toBe(400)
      expect(Object.keys(answer.body.fields ?? {}), JSON.stringify(target)).toEqual(['targetVersion'])
    }
  })

  test('a bad body: more versions that are none, a flag that is no boolean, a body that is no object, a body over 4 KB', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const headers = await admin.withStepUp(ADMIN.password)
    const bad = async (body: unknown) => admin.call('POST', '/updates/install', body, headers)

    for (const target of ['latest', 'v2026.12.3\n', '', 42, null]) {
      const answer = await bad({ targetVersion: target })
      expect(answer.status, JSON.stringify(target)).toBe(400)
      expect(Object.keys(answer.body.fields ?? {}), JSON.stringify(target)).toEqual(['targetVersion'])
    }

    const flag = await bad({ targetVersion: 'v2026.12.3', confirmRunningWork: 'yes' })
    expect(flag.status).toBe(400)
    expect(Object.keys(flag.body.fields)).toEqual(['confirmRunningWork'])

    const notObject = await admin.call('POST', '/updates/install', [1, 2], headers)
    expect(notObject.status).toBe(400)
    expect(notObject.body.code).toBe('bad_request')

    const huge = await admin.call('POST', '/updates/install', { targetVersion: 'v2026.12.3', padding: 'x'.repeat(5000) }, headers)
    expect(huge.status).toBe(413)
    expect(huge.body.code).toBe('payload_too_large')
  })

  test('the install endpoint is rate limited like the other sensitive actions: a burst ends in 429 with a Retry-After', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const headers = await admin.withStepUp(ADMIN.password)
    const statuses: number[] = []
    let limited: Awaited<ReturnType<ApiClient['call']>> | null = null
    for (let i = 0; i < 14 && !limited; i += 1) {
      const answer = await admin.call('POST', '/updates/install', { targetVersion: 'v2026.12.3', confirmRunningWork: 'no' }, headers)
      statuses.push(answer.status)
      if (answer.status === 429) limited = answer
    }
    expect(limited, 'a 429 within 14 calls; answers: ' + statuses.join(',')).not.toBeNull()
    // the first calls were answered by the endpoint itself (400), not by the limiter
    expect(statuses.slice(0, 5)).toEqual([400, 400, 400, 400, 400])
    expect(limited!.headers.get('retry-after'), 'Retry-After tells when to try again').toMatch(/^\d+$/)
  })

  test('the run endpoints: 204 while there is no run, 404 for a log that does not exist (also for ids that are not one)', async ({ clientIp }) => {
    const admin = await adminOf(clientIp)
    const run = await admin.call('GET', '/updates/run')
    expect(run.status).toBe(204)
    for (const id of ['3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11', 'not-a-run', '..%2F..%2Fupdater', '3F0C9A52-6C0E-4A4E-9D55-7A1D2B9C0E11']) {
      const log = await admin.call('GET', `/updates/run/${id}/log`)
      expect(log.status, id).toBe(404)
      expect(log.body.code, id).toBe('not_found')
    }
  })
})
