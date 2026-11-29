// Sign-in, forced password change, sessions and role-gated routes.
import { ADMIN } from '../scripts/config.ts'
import { ApiClient, CHANGED_PASSWORD, USER_PASSWORD, adminClient, nextClientIp } from '../support/api.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, fieldMessage, signOut, typeInto } from '../support/ui.ts'
import { filler, randomPassword, wrongPassword } from '../support/secrets.ts'

test.describe('sign-in', () => {
  test('a user signs in with the form, stays signed in on F5 and signs out again', async ({ page, newUser }) => {
    const user = await newUser()
    await page.goto('/')
    await expect(page).toHaveURL(/\/login/)

    const signIn = page.getByRole('button', { name: 'Anmelden', exact: true })
    // the button waits for both fields
    await expect(signIn).toBeDisabled()
    await page.getByLabel('Benutzername').fill(user.username)
    await expect(signIn).toBeDisabled()
    await page.getByLabel('Passwort', { exact: true }).fill(user.password)
    await expect(signIn).toBeEnabled()
    await signIn.click()

    await expect(page).toHaveURL(/\/$/)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(page.getByRole('button', { name: new RegExp(user.username) })).toBeVisible()

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    expect(new URL(page.url()).pathname).toBe('/')

    await signOut(page)
    expect(await page.evaluate(() => localStorage.getItem('klarix_token'))).toBeNull()
    // a protected address leads back to the sign-in page now
    await page.goto('/accounts')
    await expect(page).toHaveURL(/\/login/)
  })

  test('a wrong password is answered with a complete, copyable error and the form stays where it is', async ({ page, newUser }) => {
    const user = await newUser()
    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(user.username)
    await page.getByLabel('Passwort', { exact: true }).fill(wrongPassword())
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()

    const notice = errorNotice(page)
    await expect(notice).toContainText('Anmeldung fehlgeschlagen')
    await expect(notice).toContainText('auth.invalid_credentials')
    await expect(notice).toContainText('Benutzername oder Passwort falsch.')
    await expect(notice.getByRole('button', { name: 'Kopieren' })).toBeVisible()
    await expect(page).toHaveURL(/\/login/)
    // the answer does not give away whether the name exists: unknown names get the very same text
    await page.getByLabel('Benutzername').fill('gibt-es-nicht')
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(errorNotice(page)).toContainText('Benutzername oder Passwort falsch.')
  })

  test('the first administrator of the run signs in', async ({ page }) => {
    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(ADMIN.username)
    await page.getByLabel('Passwort', { exact: true }).fill(ADMIN.password)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(page).toHaveURL(/\/$/)
    // the entry exists twice for an administrator: in the sidebar and as the gear in the top bar
    await expect(page.getByRole('link', { name: 'App-Administration' })).toHaveCount(2)
  })
})

test.describe('forced password change', () => {
  test('is the only usable screen until the password is changed; live rules, server errors at the field, then the app opens', async ({ page, newUser, api }) => {
    const user = await newUser({ mustChangePassword: true })

    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(user.username)
    await page.getByLabel('Passwort', { exact: true }).fill(user.password)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(page).toHaveURL(/\/change-password/)
    await expect(page.getByRole('heading', { name: 'Neues Passwort festlegen' })).toBeVisible()

    // other addresses lead back here, in the browser and on the server
    await page.goto('/accounts')
    await expect(page).toHaveURL(/\/change-password/)
    const session = await api.login(user.username, user.password)
    expect(session.data.mustChangePassword).toBe(true)
    const blocked = await api.call('GET', '/accounts')
    expect(blocked.status).toBe(403)
    expect(blocked.body.code).toBe('auth.password_change_required')

    const current = page.getByLabel('Aktuelles Passwort')
    const next = page.getByLabel('Neues Passwort', { exact: true })
    const repeat = page.getByLabel('Neues Passwort wiederholen')

    // every message is there on the keystroke, before any blur or click
    await typeInto(next, filler(3))
    await expect(fieldMessage(page, 'next')).toContainText('Zu kurz: 3 von mindestens 8 Zeichen.')
    await typeInto(repeat, 'x')
    await expect(fieldMessage(page, 'repeat')).toContainText('Stimmt nicht')
    await next.fill('')
    await next.pressSequentially(CHANGED_PASSWORD)
    await expect(fieldMessage(page, 'next')).toBeEmpty()
    await repeat.fill('')
    await repeat.pressSequentially(CHANGED_PASSWORD)
    await expect(fieldMessage(page, 'repeat')).toBeEmpty()

    // wrong current password: the server's answer sits at the field and goes away when the field is edited
    await current.fill(wrongPassword())
    await page.getByRole('button', { name: 'Passwort speichern' }).click()
    await expect(fieldMessage(page, 'current')).not.toBeEmpty()
    await expect(page).toHaveURL(/\/change-password/)
    await current.fill('')
    await expect(fieldMessage(page, 'current')).toContainText('Pflichtfeld')
    await current.pressSequentially(user.password)
    await expect(fieldMessage(page, 'current')).toBeEmpty()

    await page.getByRole('button', { name: 'Passwort speichern' }).click()
    await expect(page).toHaveURL(/\/$/)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()

    // the new password works, the old one does not (checked on a client address of its own)
    const check = new ApiClient(nextClientIp(test.info().parallelIndex))
    const old = await check.call('POST', '/auth/login', { username: user.username, password: user.password })
    expect(old.status).toBe(401)
    expect((await check.call('POST', '/auth/login', { username: user.username, password: CHANGED_PASSWORD })).status).toBe(200)
  })
})

test.describe('sessions and roles', () => {
  test('a session that an administrator ends is answered with a notice on the sign-in page', async ({ page, asNewUser }) => {
    const { user } = await asNewUser({ path: '/profile' })
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()

    // the administrator resets the password: every session of the user ends at once
    const admin = await adminClient(test.info().parallelIndex)
    const stepUp = await admin.withStepUp(ADMIN.password)
    await admin.ok('PUT', `/users/${user.userId}/password`, { newPassword: randomPassword() }, stepUp)

    // the next thing the user does is answered with 401 session_revoked and ends on the sign-in page with the reason
    await page.getByRole('link', { name: 'Dashboard' }).click()
    await expect(page).toHaveURL(/\/login/)
    await expect(page.getByRole('status').filter({ hasText: 'Deine Sitzung wurde beendet' })).toBeVisible()
    expect(await page.evaluate(() => localStorage.getItem('klarix_token'))).toBeNull()
  })

  test('a normal user sees no administration and gets 403 from the page and from the server', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(page.getByRole('link', { name: 'App-Administration' })).toHaveCount(0)

    await page.goto('/admin?tab=users')
    await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
    // the frame stays: the user can leave
    await expect(page.getByRole('link', { name: 'Konten', exact: true })).toBeVisible()

    for (const path of ['/users', '/system/info', '/activity-log', '/updates']) {
      const result = await api.call('GET', path)
      expect(result.status, `GET ${path}`).toBe(403)
      expect(result.body.code).toBe('auth.admin_required')
    }
  })

  test('an administrator reaches every administration tab, the old addresses lead to the tabs', async ({ page, asAdmin }) => {
    await asAdmin('/admin')
    await expect(page.getByRole('heading', { name: 'App-Administration', level: 1 })).toBeVisible()
    for (const [old, tab] of [['/admin/users', 'users'], ['/admin/activity-log', 'log'], ['/admin/settings', 'system'], ['/admin/server', 'server']] as const) {
      await page.goto(old)
      await expect(page).toHaveURL(new RegExp(`/admin\\?tab=${tab}`))
    }
  })

  test('the idle timeout warns after 8 minutes and signs out after 10 (fake clock)', async ({ page, newUser }) => {
    const user = await newUser()
    await page.clock.install()
    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(user.username)
    await page.getByLabel('Passwort', { exact: true }).fill(USER_PASSWORD)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()

    await page.clock.runFor('08:30')
    await expect(page.getByRole('dialog')).toBeVisible()
    await page.clock.runFor('02:00')
    await expect(page).toHaveURL(/\/login/)
  })

  test('an expired access token is renewed silently through the refresh cookie; the view stays', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile' })
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    // the access token is useless now (as if its 15 minutes were over); the cookie is intact
    await page.evaluate(() => localStorage.setItem('klarix_token', 'abgelaufen'))
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    await expect(page.getByLabel('Anzeigename')).not.toHaveValue('')
    expect(await page.evaluate(() => localStorage.getItem('klarix_token'))).not.toBe('abgelaufen')
    expect(new URL(page.url()).pathname).toBe('/profile')
  })
})

test.describe('refresh tokens and lockout (server)', () => {
  test('the refresh cookie rotates; using an old one again ends every session of the user', async ({ api, newUser }) => {
    const user = await newUser()
    const session = await api.login(user.username, user.password)
    const first = session.refreshCookie!
    expect(first).toBeTruthy()

    const refreshed = await api.call('POST', '/auth/refresh', undefined, { cookie: `klarix_refresh=${first}` })
    expect(refreshed.status).toBe(200)
    const second = refreshed.headers.getSetCookie().map((c) => c.split(';')[0]).find((c) => c.startsWith('klarix_refresh='))!.slice('klarix_refresh='.length)
    expect(second).not.toBe(first)
    // the cookie is httpOnly, scoped to the auth path and never readable by scripts
    const flags = refreshed.headers.getSetCookie().find((c) => c.startsWith('klarix_refresh='))!.toLowerCase()
    expect(flags).toContain('httponly')
    expect(flags).toContain('samesite=strict')
    expect(flags).toContain('path=/api/auth')

    // the old cookie again: replay detection (a short grace period for two tabs answers refresh_conflict first)
    const replay = await api.call('POST', '/auth/refresh', undefined, { cookie: `klarix_refresh=${first}` })
    expect(replay.status).toBe(401)
    expect(['auth.refresh_reused', 'auth.refresh_conflict']).toContain(replay.body.code)
  })

  test('five wrong passwords lock the account, also against the right password; the answer is complete and says how long', async ({ api, newUser, page }) => {
    const user = await newUser()
    for (let i = 0; i < 4; i += 1) {
      const wrong = await api.call('POST', '/auth/login', { username: user.username, password: wrongPassword() })
      expect(wrong.status).toBe(401)
    }
    // the fifth failed attempt is the one that locks the account
    expect((await api.call('POST', '/auth/login', { username: user.username, password: wrongPassword() })).status).toBe(429)
    const locked = await api.call('POST', '/auth/login', { username: user.username, password: user.password })
    expect(locked.status).toBe(429)
    expect(locked.body.code).toBe('auth.account_locked')
    expect(locked.body.message).toMatch(/Minuten|Minute/)
    expect(locked.headers.get('retry-after')).toBeTruthy()

    // the sign-in page shows the same answer completely, with its code
    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(user.username)
    await page.getByLabel('Passwort', { exact: true }).fill(user.password)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    const notice = errorNotice(page)
    await expect(notice).toContainText('auth.account_locked')
    await expect(notice).toContainText(locked.body.message)
  })
})

test.describe('the browser guard itself', () => {
  // A positive control: the guard of the test base must catch a native dialog, otherwise "no browser dialogs" proves nothing.
  test('a window.confirm in the page is caught and fails the test (expected to fail)', async ({ page }) => {
    test.fail()
    await page.goto('/login')
    const shown = page.waitForEvent('dialog')
    await page.evaluate(() => {
      setTimeout(() => window.confirm('Wirklich?'), 0)
    })
    await shown
  })
})
