// Security behaviour of wave 7, seen from the browser: replacing the authenticator app asks for step-up, logout works with an expired access
// token, and a refused FinTS address is shown completely at the field. (Passkeys need a secure context: specs/security.secure.spec.ts.)
import { API_URL } from '../scripts/config.ts'
import { ApiClient, USER_PASSWORD, nextClientIp } from '../support/api.ts'
import { expiredAccessToken } from '../support/jwt.ts'
import { totpCode, waitForStepRoom } from '../support/totp.ts'
import { enableTotp, signInWithCode } from '../support/twofactor.ts'
import { expect, test } from '../support/test.ts'
import { dashboardData, errorNotice, fieldMessage, signOut } from '../support/ui.ts'
import { randomPin, wrongPassword } from '../support/secrets.ts'

const QR_NAME = 'QR-Code für die Zwei-Faktor-Authentifizierung'

test.describe('replacing the authenticator app', () => {
  test('asks for password and the current code first; the old app keeps working until the new code is confirmed, then only the new one and the new recovery codes do', async ({ page, newUser, signIn }, testInfo) => {
    test.setTimeout(120_000)
    // The test uses the codes -1, 0 and +1 of the old secret; the server accepts a step only within one step of its own clock
    await waitForStepRoom()
    const user = await newUser()
    const { api } = await signIn(user, '/')
    const old = await enableTotp(api) // uses the code of step -1
    const worker = testInfo.parallelIndex

    await page.goto('/profile?tab=security')
    await expect(page.getByText('Beim Anmelden wird zusätzlich ein Code abgefragt')).toBeVisible()
    await page.getByRole('button', { name: 'Authenticator-App ersetzen' }).click()

    // 1. nothing new exists before the confirmation: the step-up dialog is the only thing on offer, no QR code, no secret yet
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await expect(stepUp.getByLabel('Code aus der Authenticator-App')).toBeVisible()
    await expect(page.getByRole('img', { name: QR_NAME })).toHaveCount(0)
    expect((await api.ok('GET', '/profile/2fa/status')).setupPending).toBe(false)

    // a wrong password and a wrong code are each answered inside the dialog, nothing starts
    await stepUp.getByLabel('Dein Passwort').fill(wrongPassword())
    await stepUp.getByLabel('Code aus der Authenticator-App').fill(totpCode(old.secret, 0))
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(stepUp.locator('.cl-field-message-text')).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(USER_PASSWORD)
    await expect(stepUp.locator('.cl-field-message-text')).toHaveCount(0)
    await stepUp.getByLabel('Code aus der Authenticator-App').fill('000000')
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(stepUp.locator('.cl-field-message-text')).toBeVisible()
    await expect(page.getByRole('img', { name: QR_NAME })).toHaveCount(0)

    // 2. password and the current code of the old app: the new setup starts (step -1 was used when switching it on, 0 is used here)
    await stepUp.getByLabel('Code aus der Authenticator-App').fill(totpCode(old.secret, 0))
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(stepUp).toBeHidden()
    const setup = page.getByRole('dialog', { name: 'Authenticator-App ersetzen' })
    await expect(setup.getByRole('img', { name: QR_NAME })).toBeVisible()
    const manualKey = setup.getByLabel('Manueller Schlüssel (falls Scannen nicht möglich ist)')
    await expect(manualKey).toHaveValue(/^[A-Z2-7]{32}$/)
    const newSecret = await manualKey.inputValue()
    expect(newSecret).not.toBe(old.secret)

    // 3. the new secret is only pending: the old app still signs in (step +1 of the old secret), the new code is not accepted for sign-in yet
    expect(await api.ok('GET', '/profile/2fa/status')).toEqual({ enabled: true, setupPending: true })
    const oldStillWorks = await signInWithCode(user.username, user.password, totpCode(old.secret, 1), worker)
    expect(oldStillWorks.status, JSON.stringify(oldStillWorks.body)).toBe(200)
    const newTooEarly = await signInWithCode(user.username, user.password, totpCode(newSecret, 0), worker)
    expect(newTooEarly.status).toBe(401)

    // 4. a wrong confirmation code is answered and changes nothing
    await setup.getByLabel('Code aus der Authenticator-App').fill('000000')
    await setup.getByRole('button', { name: 'Bestätigen und aktivieren' }).click()
    await expect(errorNotice(setup, 'Der Code konnte nicht bestätigt werden')).toBeVisible()
    expect(await api.ok('GET', '/profile/2fa/status')).toEqual({ enabled: true, setupPending: true })

    // 5. the right code of the new app confirms: new recovery codes are shown once
    await setup.getByLabel('Code aus der Authenticator-App').fill(totpCode(newSecret, 0))
    await setup.getByRole('button', { name: 'Bestätigen und aktivieren' }).click()
    const codes = setup.getByRole('list', { name: 'Wiederherstellungscodes' }).getByRole('listitem')
    await expect(codes).toHaveCount(10)
    const newRecovery = await codes.allTextContents()
    expect(newRecovery.some((code) => old.recoveryCodes.includes(code))).toBe(false)
    await setup.getByRole('button', { name: 'Fertig' }).click()
    await expect(page.getByRole('dialog', { name: 'Authenticator-App ersetzen' })).toBeHidden()
    expect(await api.ok('GET', '/profile/2fa/status')).toEqual({ enabled: true, setupPending: false })

    // 6. afterwards only the new app and the new recovery codes work: the old recovery codes are void
    const oldRecovery = await signInWithCode(user.username, user.password, old.recoveryCodes[0], worker)
    expect(oldRecovery.status).toBe(401)
    const newApp = await signInWithCode(user.username, user.password, totpCode(newSecret, 1), worker)
    expect(newApp.status, JSON.stringify(newApp.body)).toBe(200)
    const newRecoveryLogin = await signInWithCode(user.username, user.password, newRecovery[0], worker)
    expect(newRecoveryLogin.status, JSON.stringify(newRecoveryLogin.body)).toBe(200)
  })

  test('over the API: without the step-up the new setup is refused and the old app stays; after the confirmation an unused code of the old secret is rejected', async ({ newUser, signIn }, testInfo) => {
    test.setTimeout(120_000)
    await waitForStepRoom()
    const user = await newUser()
    const { api } = await signIn(user, '/')
    const old = await enableTotp(api) // step -1
    const worker = testInfo.parallelIndex

    // no step-up: 403 with its own code, nothing is pending afterwards
    const refused = await api.call('POST', '/profile/2fa/setup')
    expect(refused.status).toBe(403)
    expect(refused.body.code).toBe('auth.step_up_required')
    expect(await api.ok('GET', '/profile/2fa/status')).toEqual({ enabled: true, setupPending: false })

    // a step-up with the password only is not enough while the authenticator app is on
    const passwordOnly = await api.call('POST', '/auth/step-up', { password: user.password })
    expect(passwordOnly.status).toBeGreaterThanOrEqual(400)
    expect(passwordOnly.status).toBeLessThan(500)

    // step-up with password and the code of step 0, then the setup starts and is confirmed with the new secret
    const stepUp = await api.ok<{ stepUpToken: string }>('POST', '/auth/step-up', { password: user.password, code: totpCode(old.secret, 0) })
    const setup = await api.ok<{ manualEntryKey: string }>('POST', '/profile/2fa/setup', undefined, { 'X-Klarix-StepUp': stepUp.stepUpToken })
    const confirmed = await api.call('POST', '/profile/2fa/confirm', { code: totpCode(setup.manualEntryKey, 0) })
    expect(confirmed.status, JSON.stringify(confirmed.body)).toBe(200)

    // step +1 of the OLD secret was never used and lies inside the server's window: it is refused only because the old secret is gone
    const oldCode = await signInWithCode(user.username, user.password, totpCode(old.secret, 1), worker)
    expect(oldCode.status).toBe(401)
    const fresh = await signInWithCode(user.username, user.password, totpCode(setup.manualEntryKey, 1), worker)
    expect(fresh.status, JSON.stringify(fresh.body)).toBe(200)
  })
})

test.describe('logout with an expired access token', () => {
  test('the sign-out button ends the session on the server although the access token has expired: the refresh cookie is dead afterwards', async ({ page, newUser, signIn }, testInfo) => {
    const user = await newUser()
    // The sign-out button is drawn before the dashboard asks for its data (that request waits for the dashboard settings). A request that
    // leaves after the token below has expired is refused and renews the token through the refresh cookie, as it should; the logout would
    // then carry the fresh token. So the token expires only once the dashboard has its data and the page is quiet.
    const loaded = dashboardData(page)
    const { session } = await signIn(user, '/')
    expect(session.refreshCookie).toBeTruthy()
    await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
    await loaded

    const refreshCalls: string[] = []
    page.on('request', (request) => {
      if (request.url().includes('/api/auth/refresh')) refreshCalls.push(request.url())
    })

    // the stored access token expires (correctly signed, its lifetime ended an hour ago)
    const expired = expiredAccessToken({ userId: user.userId, username: user.username })
    await page.evaluate((token) => localStorage.setItem('klarix_token', token), expired)
    const logoutResponse = page.waitForResponse((response) => response.url().endsWith('/api/auth/logout'))
    await signOut(page)
    const response = await logoutResponse
    // the request went out with the expired token, the server answered 200 anyway and cleared the cookie
    expect(response.request().headers().authorization).toBe(`Bearer ${expired}`)
    expect(response.status()).toBe(200)
    expect(await response.headerValue('set-cookie')).toMatch(/klarix_refresh=;/)
    expect(refreshCalls, 'no refresh attempt may come before the logout').toEqual([])
    await expect.poll(() => page.evaluate(() => localStorage.getItem('klarix_token'))).toBeNull()

    // the old refresh cookie cannot be used any more
    const replay = new ApiClient(nextClientIp(testInfo.parallelIndex))
    const replayed = await replay.call('POST', '/auth/refresh', {}, { cookie: `klarix_refresh=${session.refreshCookie}` })
    expect(replayed.status).toBe(401)
    expect(replayed.body.code).toBe('auth.refresh_invalid')
  })

  test('over the API: expired, broken and foreign Authorization headers are fine, the cookie is revoked each time, the CSRF header is still required', async ({ newUser }, testInfo) => {
    const user = await newUser()
    const expired = expiredAccessToken({ userId: user.userId, username: user.username })
    const worker = testInfo.parallelIndex

    // a fresh sign-in (own refresh cookie) per header variant
    const signInCookie = async () => {
      const client = new ApiClient(nextClientIp(worker))
      const session = await client.login(user.username, user.password)
      return { client, cookie: `klarix_refresh=${session.refreshCookie}` }
    }
    const refreshWith = (cookie: string) => new ApiClient(nextClientIp(worker)).call('POST', '/auth/refresh', {}, { cookie })

    for (const authorization of [`Bearer ${expired}`, 'Bearer not.a.token', 'Basic dXNlcjpwdw==']) {
      const { cookie } = await signInCookie()
      const out = await new ApiClient(nextClientIp(worker)).call('POST', '/auth/logout', undefined, { authorization, cookie })
      expect(out.status, authorization).toBe(200)
      expect(out.headers.getSetCookie().join('\n'), authorization).toMatch(/klarix_refresh=;/)
      const dead = await refreshWith(cookie)
      expect(dead.status, authorization).toBe(401)
      expect(dead.body.code, authorization).toBe('auth.refresh_invalid')
    }

    // idempotent: no cookie, unknown cookie
    expect((await new ApiClient(nextClientIp(worker)).call('POST', '/auth/logout')).status).toBe(200)
    expect((await new ApiClient(nextClientIp(worker)).call('POST', '/auth/logout', undefined, { cookie: 'klarix_refresh=unknown' })).status).toBe(200)

    // without the CSRF header the request is refused and does NOT revoke the session
    const { cookie } = await signInCookie()
    const noCsrf = await fetch(`${API_URL}/api/auth/logout`, { method: 'POST', headers: { 'x-e2e-client-ip': nextClientIp(worker), cookie, authorization: `Bearer ${expired}` } })
    expect(noCsrf.status).toBe(403)
    expect((await refreshWith(cookie)).status).toBe(200)
  })
})

test.describe('refused FinTS address', () => {
  // The e2e backend runs with FINTS_ALLOW_PRIVATE_HOSTS=true (scripts/stack.ts), so loopback is allowed there; the cloud metadata address stays
  // refused even then, which gives the REAL server answer bank.url_not_allowed without a second backend or a mocked response.
  const METADATA_URL = 'https://169.254.169.254/fints'
  const FULL_MESSAGE =
    'Die FinTS-Adresse (169.254.169.254) ist nicht zulässig: Klarix verbindet sich nur mit Bank-Servern im Internet. Der Name muss sich zu einer öffentlichen Adresse auflösen lassen; Adressen im lokalen Netz oder auf diesem Server sind gesperrt. Bitte die FinTS-Adresse prüfen.'

  test('the FinTS-URL field shows the complete message of the server, nothing is created, and the message is not cut off', async ({ page, asNewUser }) => {
    const { api } = await asNewUser({ path: '/accounts' })
    await page.getByRole('button', { name: /Konto hinzufügen/ }).first().click()
    const dialog = page.getByRole('dialog', { name: 'Konto hinzufügen' })
    await dialog.getByLabel('Bankname').fill('Metadaten Bank E2E')
    await dialog.getByLabel('Bankname').press('Escape')
    await dialog.getByLabel('BLZ', { exact: false }).first().fill('12345678')
    await dialog.getByLabel('FinTS-URL').fill(METADATA_URL)
    await dialog.getByRole('button', { name: 'Weiter' }).click()
    await page.getByLabel('Online-Banking-Benutzername').fill('e2e-bankuser')
    await page.getByLabel('PIN').fill(randomPin())
    await page.getByLabel('IBAN').fill('DE89370400440532013000')
    await page.getByRole('dialog').getByRole('button', { name: 'Konto hinzufügen', exact: true }).click()

    // the server refuses: the dialog returns to the bank step and the field carries the whole text
    const message = fieldMessage(page, 'url')
    await expect(message).toContainText(FULL_MESSAGE)
    await expect(page.getByLabel('FinTS-URL')).toBeVisible()

    // complete: the text is neither clipped nor ellipsised (all of it fits the box it is in)
    const clipped = await message.evaluate((element) => {
      const text = element.querySelector('.cl-field-message-text') ?? element
      const style = getComputedStyle(text)
      return {
        overflowX: text.scrollWidth > text.clientWidth + 1,
        overflowY: text.scrollHeight > text.clientHeight + 1,
        ellipsis: style.textOverflow === 'ellipsis',
        clamp: style.getPropertyValue('-webkit-line-clamp'),
      }
    })
    expect(clipped.overflowX).toBe(false)
    expect(clipped.overflowY).toBe(false)
    expect(clipped.ellipsis).toBe(false)
    expect(['none', '']).toContain(clipped.clamp)

    // nothing was stored: no connection of this user
    expect(await api.ok('GET', '/bank-connections')).toEqual([])
  })

  test('over the API: internal and metadata addresses are refused with the code at creation; a loopback address passes only with the operator switch', async ({ asNewUser }) => {
    const { api } = await asNewUser({ path: '/' })
    const base = { bankName: 'Adresse E2E', blzCode: 12345678, username: 'u', pin: 'p', iban: 'DE89370400440532013000', accountName: 'Adresse E2E' }
    // refused even with FINTS_ALLOW_PRIVATE_HOSTS=true: cloud metadata and the unspecified address
    for (const host of ['169.254.169.254', '[fd00:ec2::254]', '100.100.100.200', '0.0.0.0']) {
      const refused = await api.call('POST', '/bank-connections', { ...base, finTsUrl: `https://${host}/fints` })
      expect(refused.status, host).toBe(400)
      expect(refused.body.code, host).toBe('bank.url_not_allowed')
      expect(refused.body.message, host).toContain('nicht zulässig')
    }
    expect(await api.ok('GET', '/bank-connections')).toEqual([])
    // the suite's own bank test address (loopback) is accepted only because of the switch in scripts/stack.ts
    const allowed = await api.call('POST', '/bank-connections', { ...base, finTsUrl: 'https://127.0.0.1:1/fints' })
    expect(allowed.status, JSON.stringify(allowed.body)).toBe(200)
  })
})
