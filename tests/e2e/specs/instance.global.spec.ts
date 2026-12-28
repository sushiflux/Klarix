// Settings that change the whole instance (maintenance mode, announcement banner, module switches, password policy). They affect every user, so
// this file runs alone and last (project "instance", one worker, in file order) and puts everything back in afterEach, even when a test fails.
import { ADMIN } from '../scripts/config.ts'
import { adminClient } from '../support/api.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { dashboardData, fieldMessage, loadedAfter, successMessage, typeInto } from '../support/ui.ts'
import { filler } from '../support/secrets.ts'

async function setSettings(patch: Record<string, unknown>) {
  const admin = await adminClient(test.info().parallelIndex)
  const headers = await admin.withStepUp(ADMIN.password)
  const current = await admin.ok<Record<string, unknown>>('GET', '/app-settings')
  await admin.ok('PUT', '/app-settings', { ...current, ...patch }, headers)
  await admin.ok('POST', '/app-settings/flush-cache')
}

test.afterEach(async () => {
  await setSettings({
    maintenanceEnabled: false, maintenanceMessage: '', announcementEnabled: false, announcementText: '', announcementType: 'info',
    featureGoals: true, featureDebts: true, featureBudgets: true, securityMinPasswordLength: 8, securityRequireUppercase: false, securityRequireNumber: false,
  })
})

test.describe('maintenance mode', () => {
  test('the administrator switches it on and off in the settings and stays in place; administrators keep working meanwhile', async ({ page, asAdmin }) => {
    await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
    await expect(page.getByRole('heading', { name: 'App-Administration', level: 1 })).toBeVisible()
    const toggle = page.getByRole('switch', { name: 'Wartungsmodus aktivieren' })
    await expect(toggle).not.toBeChecked()
    await toggle.click()
    await expect(toggle).toBeChecked()
    await page.getByLabel('Nachricht an die Benutzer').fill('Wartung E2E: Klarix ist gleich wieder da.')
    await page.getByRole('button', { name: 'Speichern' }).click()

    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(successMessage(page, 'Einstellungen gespeichert.')).toBeVisible()
    // saving keeps the user on the tab
    expect(new URL(page.url()).searchParams.get('tab')).toBe('system')

    // the administrator's own session is not affected
    await page.getByRole('link', { name: 'Dashboard' }).first().click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await loadedAfter(page, '/app-settings', () => page.goto('/admin?tab=system'))
    await page.getByRole('switch', { name: 'Wartungsmodus aktivieren' }).click()
    await page.getByRole('button', { name: 'Speichern' }).click()
    // the confirmation lives in the memory of the page: after the reload it has to be given again
    await page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' }).getByLabel('Dein Passwort').fill(ADMIN.password)
    await page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' }).getByRole('button', { name: 'Bestätigen' }).click()
    await expect(successMessage(page, 'Einstellungen gespeichert.')).toBeVisible()
    await expect(page.getByRole('switch', { name: 'Wartungsmodus aktivieren' })).not.toBeChecked()
  })

  test('users get the 503 page with the message of the administrator and can come back; sign-in, version and health stay open', async ({ page, newUser, signIn, api }) => {
    const user = await newUser()
    const loaded = dashboardData(page)
    await signIn(user, '/')
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    // nothing of the dashboard may still be in flight when maintenance starts, or its 503 would raise the notice before the click below
    await loaded

    await setSettings({ maintenanceEnabled: true, maintenanceMessage: 'Wartung E2E: Klarix ist gleich wieder da.' })

    // the server side: every call of a normal user is answered 503 with the message, the open ones still answer
    const blocked = await api.call('GET', '/accounts')
    expect(blocked.status).toBe(503)
    expect(blocked.body.code).toBe('maintenance')
    expect(blocked.body.message).toBe('Wartung E2E: Klarix ist gleich wieder da.')
    expect(blocked.headers.get('retry-after')).toBe('300')
    for (const path of ['/health', '/version', '/app-settings/public', '/auth/rules']) {
      expect((await api.call('GET', path)).status, `GET ${path}`).toBe(200)
    }

    // the page: the next request ends in the full-page 503 notice (always English) with the message
    await page.getByRole('link', { name: 'Konten', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Temporarily unavailable' })).toBeVisible()
    await expect(page.locator('.cl-status-text', { hasText: 'Wartung E2E: Klarix ist gleich wieder da.' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible()

    // still in maintenance: trying again stays on the notice
    await page.getByRole('button', { name: 'Try again' }).click()
    await expect(page.getByRole('heading', { name: 'Temporarily unavailable' })).toBeVisible()

    await setSettings({ maintenanceEnabled: false, maintenanceMessage: '' })
    // The notice also checks again by itself every 30 s (ApiStatusGate): on a slow machine that check can end it before the click. Either way the app
    // must be back at once, which the two assertions below demand; a button that did nothing would leave the notice up and fail them.
    await page.getByRole('button', { name: 'Try again' }).click({ timeout: 3_000 }).catch(() => undefined)
    await expect(page.getByRole('heading', { name: 'Temporarily unavailable' })).toBeHidden()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 }).or(page.getByRole('heading', { name: 'Konten', level: 1 }))).toBeVisible()
  })

  test('the sign-in page works during maintenance and an administrator can sign in', async ({ page }) => {
    await setSettings({ maintenanceEnabled: true, maintenanceMessage: 'Wartung E2E' })
    await page.goto('/login')
    await expect(page.getByRole('heading', { name: 'Willkommen zurück' })).toBeVisible()
    await page.getByLabel('Benutzername').fill(ADMIN.username)
    await page.getByLabel('Passwort', { exact: true }).fill(ADMIN.password)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(page).toHaveURL(/\/$/)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  })
})

test.describe('announcement banner', () => {
  test('lies over the content (nothing moves), can be dismissed and stays dismissed after F5', async ({ page, newUser, signIn }) => {
    const user = await newUser()
    await signIn(user, '/profile')
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    const before = await snapshot(page)

    await setSettings({ announcementEnabled: true, announcementText: 'Ankündigung E2E: Wartung am Freitag.', announcementType: 'warning' })
    await page.reload()
    const banner = page.getByRole('status').filter({ hasText: 'Ankündigung E2E: Wartung am Freitag.' })
    await expect(banner).toBeVisible()
    const after = await snapshot(page)
    // a rare banner is laid over the content: the content is where it was
    const content = { ...before, boxes: Object.fromEntries(Object.entries(before.boxes).filter(([key]) => key.startsWith('h1') || key.startsWith('input') || key.startsWith('label'))) }
    expectNothingMoved(content, after, 'announcement banner appears')

    await banner.getByRole('button', { name: 'Hinweis ausblenden' }).click()
    await expect(banner).toBeHidden()
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    await expect(page.getByRole('status').filter({ hasText: 'Ankündigung E2E' })).toHaveCount(0)
  })
})

test.describe('module switches', () => {
  test('a switched-off module disappears from the sidebar and is refused by the server', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await api.ok('POST', '/accounts', { name: 'Modul E2E', type: 'Girokonto', color: '#3457d5', isDefault: true, currentBalance: 1 })
    await page.goto('/goals')
    await expect(page.getByRole('link', { name: 'Sparziele' })).toBeVisible()

    await setSettings({ featureGoals: false })
    expect((await api.call('GET', '/goals')).status).toBe(403)
    expect((await api.call('GET', '/goals')).body.code).toBe('feature.disabled')

    // the finance group of the sidebar is open on a finance page: the other modules are listed, the switched-off one is not
    await page.goto('/transactions')
    await expect(page.getByRole('link', { name: 'Budget-Planer' })).toBeVisible()
    await expect(page.getByRole('link', { name: 'Sparziele' })).toHaveCount(0)
  })
})

test.describe('password policy', () => {
  test('the rules of the administrator reach the forms live and the server', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/profile?tab=security' })
    await setSettings({ securityMinPasswordLength: 12, securityRequireNumber: true })
    await page.reload()
    const form = page.getByRole('region', { name: 'Passwort ändern' })
    await typeInto(form.getByLabel('Neues Passwort', { exact: true }), filler(3))
    await expect(fieldMessage(form, 'next')).toContainText('Zu kurz: 3 von mindestens 12 Zeichen.')
    await form.getByLabel('Neues Passwort', { exact: true }).fill(filler(12))
    await expect(fieldMessage(form, 'next')).toContainText('Ziffer')
    await form.getByLabel('Neues Passwort', { exact: true }).fill(filler(12, '1'))
    await expect(fieldMessage(form, 'next')).toBeEmpty()

    // and the server enforces them for the API too
    const result = await api.login(user.username, user.password).then(() => api.call('PUT', '/profile/password', { currentPassword: user.password, newPassword: filler(7, '1') }))
    expect(result.status).toBe(400)
    expect(result.body.code).toBe('password.policy')
  })
})

test.describe('cache', () => {
  test('"Zwischenspeicher leeren" confirms in place', async ({ page, asAdmin }) => {
    await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
    // The button stands at the left edge of its row at every width, before and after the message (it used to drift with the text length)
    const button = page.getByRole('button', { name: 'Zwischenspeicher leeren' })
    const expectAtLeftEdge = async (state: string) => {
      for (const width of [1440, 1100, 768, 390]) {
        await page.setViewportSize({ width, height: 900 })
        await expect.poll(() => button.evaluate((el) => Math.round(Math.abs(el.getBoundingClientRect().left - el.parentElement!.getBoundingClientRect().left))), { message: `${state}, ${width} px` }).toBeLessThanOrEqual(1)
      }
    }
    await expectAtLeftEdge('before')
    await button.click()
    await expect(successMessage(page, 'Zwischenspeicher geleert.')).toBeVisible()
    await expectAtLeftEdge('after')
    expect(new URL(page.url()).searchParams.get('tab')).toBe('system')
  })
})
