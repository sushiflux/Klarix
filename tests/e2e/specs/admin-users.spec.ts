// User administration with step-up (re-authentication) and the countdown screen an administrator can switch on for a user.
import { ADMIN } from '../scripts/config.ts'
import { ApiClient, USER_PASSWORD, adminClient, nextClientIp } from '../support/api.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, fieldMessage, typeInto } from '../support/ui.ts'
import { filler, randomPassword, wrongPassword } from '../support/secrets.ts'

test.describe('users (administrator)', () => {
  test('a user is created through the dialog after the step-up, who must change the password at first sign-in', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=users')
    const name = `neu${Date.now().toString(36)}`
    await page.getByRole('button', { name: 'Neuer Benutzer' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neuer Benutzer' })
    await expect(dialog).toBeVisible()
    await expect.poll(() => new URL(page.url()).searchParams.get('dialog')).toBe('create')

    // F5 keeps the tab and the open dialog
    await page.reload()
    await expect(page.getByRole('dialog', { name: 'Neuer Benutzer' })).toBeVisible()
    expect(new URL(page.url()).searchParams.get('tab')).toBe('users')

    // live validation on the first keystroke
    await typeInto(dialog.getByLabel('Passwort', { exact: true }), filler(4))
    await expect(fieldMessage(dialog, 'password')).toContainText('Zu kurz: 4 von mindestens 8 Zeichen.')
    await typeInto(dialog.getByLabel('Benutzername'), 'mit leerzeichen')
    await expect(fieldMessage(dialog, 'username')).not.toBeEmpty()
    await dialog.getByLabel('Benutzername').fill(name)
    await dialog.getByLabel('Passwort', { exact: true }).fill(USER_PASSWORD)
    await expect(fieldMessage(dialog, 'password')).toBeEmpty()
    await expect(dialog.getByRole('switch', { name: 'Passwort bei der ersten Anmeldung ändern' })).toBeChecked()

    await dialog.getByRole('button', { name: 'Erstellen' }).click()

    // the server wants a re-authentication: own dialog (role alertdialog), a wrong password is answered at the field
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(wrongPassword())
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    // a wrong password is a calm one-line answer under the fields; it vanishes with the next keystroke
    await expect(stepUp.locator('.cl-field-message-text')).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
    await expect(stepUp.locator('.cl-field-message-text')).toHaveCount(0)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()

    // the create dialog only exists for this one thing: it closes, the list shows the new user
    await expect(page.getByRole('dialog', { name: 'Neuer Benutzer' })).toBeHidden()
    await expect(page.getByRole('button', { name: `Benutzer „${name}“ bearbeiten` })).toBeVisible()
    expect(new URL(page.url()).searchParams.get('tab')).toBe('users')

    const client = new ApiClient(nextClientIp(test.info().parallelIndex))
    const session = await client.login(name, USER_PASSWORD)
    expect(session.data.mustChangePassword).toBe(true)
    expect(session.data.role).toBe('Benutzer')
  })

  test('edit changes the role (step-up once for the next actions), the password reset ends the sessions, delete asks first', async ({ page, asAdmin, newUser }) => {
    const target = await newUser()
    await asAdmin('/admin?tab=users')

    // edit: role to administrator
    await page.getByRole('button', { name: `Benutzer „${target.username}“ bearbeiten` }).click()
    const edit = page.getByRole('dialog', { name: new RegExp(`Benutzer bearbeiten: ${target.username}`) })
    await expect(edit).toBeVisible()
    await expect.poll(() => new URL(page.url()).searchParams.get('user')).toBe(String(target.userId))
    await edit.getByRole('radio', { name: 'Administrator' }).click()
    await edit.getByRole('button', { name: 'Speichern' }).click()
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(edit).toBeHidden()
    const probe = new ApiClient(nextClientIp(test.info().parallelIndex))
    expect((await probe.login(target.username, target.password)).data.role).toBe('Administrator')

    // password reset: the confirmation is valid for five minutes, so no second step-up dialog
    await page.getByRole('button', { name: `Passwort von „${target.username}“ zurücksetzen` }).click()
    const reset = page.getByRole('dialog', { name: new RegExp(`Passwort zurücksetzen: ${target.username}`) })
    await typeInto(reset.getByLabel('Neues Passwort'), filler(4))
    await expect(fieldMessage(reset, 'password')).toContainText('Zu kurz')
    await reset.getByLabel('Neues Passwort').fill(randomPassword())
    await reset.getByRole('button', { name: 'Zurücksetzen', exact: true }).click()
    // the dialog reports the result itself and stays open until it is closed
    await expect(reset.getByText('Das Passwort wurde zurückgesetzt.')).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(reset).toBeHidden()
    await expect(page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })).toHaveCount(0)
    // the old token of the user is dead now
    const revoked = await probe.call('GET', '/accounts')
    expect(revoked.status).toBe(401)
    expect(revoked.body.code).toBe('auth.session_revoked')

    // delete: own confirm dialog; cancel keeps the user, confirm removes the account
    await page.getByRole('button', { name: `Benutzer „${target.username}“ löschen` }).click()
    const confirm = page.getByRole('alertdialog', { name: 'Benutzer löschen?' })
    await expect(confirm).toContainText(target.username)
    await confirm.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(page.getByRole('button', { name: `Benutzer „${target.username}“ bearbeiten` })).toBeVisible()
    await page.getByRole('button', { name: `Benutzer „${target.username}“ löschen` }).click()
    await page.getByRole('alertdialog', { name: 'Benutzer löschen?' }).getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByRole('button', { name: `Benutzer „${target.username}“ bearbeiten` })).toHaveCount(0)
  })

  test('the own account cannot be deleted (button and server)', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=users')
    await expect(page.getByRole('button', { name: 'Das eigene Konto kann nicht gelöscht werden' })).toBeDisabled()
    // the server says the same thing for the API
    const admin = await adminClient(test.info().parallelIndex)
    const headers = await admin.withStepUp(ADMIN.password)
    const me = await admin.ok<{ id: number; username: string }[]>('GET', '/users')
    const own = me.find((u) => u.username === ADMIN.username)!
    const result = await admin.call('DELETE', `/users/${own.id}`, undefined, headers)
    expect(result.status).toBeGreaterThanOrEqual(400)
    expect(result.status).toBeLessThan(500)
    expect(result.body.code).toBe('user.self_delete')
  })

  test('a missing step-up is answered by the server, the dialog of the UI cannot be skipped', async ({ api }) => {
    await api.login(ADMIN.username, ADMIN.password)
    const result = await api.call('POST', '/users', { username: 'ohne-stepup', password: USER_PASSWORD, displayName: 'x', role: 'Benutzer' })
    expect(result.status).toBe(403)
    expect(result.body.code).toBe('auth.step_up_required')
  })
})

test.describe('countdown screen', () => {
  test('a user with a countdown lands on it after sign-in, the numbers follow the (fixed) clock, "Weiter zur App" opens the dashboard', async ({ page, newUser }) => {
    const user = await newUser()
    const admin = await adminClient(test.info().parallelIndex)
    const headers = await admin.withStepUp(ADMIN.password)
    await admin.ok('PUT', `/users/${user.userId}`, {
      displayName: user.displayName, email: null, role: 'Benutzer', mustChangePassword: false, countdownEnabled: true,
      countdownItemsJson: JSON.stringify([{ date: '2027-01-01', time: '', title: 'Silvester E2E', note: 'Prost' }]),
    }, headers)

    // 26 Nov 2026, 12:00 in Berlin (the time zone of the browser): 35 days and 12 hours before 1 Jan 2027, independent of the host's time zone
    await page.clock.setFixedTime(new Date('2026-11-26T11:00:00Z'))
    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(user.username)
    await page.getByLabel('Passwort', { exact: true }).fill(user.password)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(page).toHaveURL(/\/countdown/)
    await expect(page.getByRole('heading', { name: 'Silvester E2E' })).toBeVisible()
    await expect(page.getByText('Prost')).toBeVisible()
    await expect(page.getByText('…sind es noch')).toBeVisible()
    await expect(page.getByText('35 Tage', { exact: true })).toBeVisible()
    await expect(page.getByText('852 Stunden', { exact: true })).toBeVisible()
    await expect(page.getByText('3.067.200.000 Millisekunden', { exact: true })).toBeVisible()

    await page.getByRole('button', { name: 'Weiter zur App' }).or(page.getByRole('link', { name: 'Weiter zur App' })).click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  })
})

test.describe('activity log', () => {
  test('the log shows the sign-in of this test and its filters live in the URL', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=log')
    await expect(page.getByText(/\d+ Einträge/)).toBeVisible()
    await page.getByRole('radio', { name: 'Anmeldung' }).click()
    await expect(page).toHaveURL(/category=Auth/)
    await page.reload()
    await expect(page.getByRole('radio', { name: 'Anmeldung' })).toBeChecked()
    await expect(errorNotice(page)).toHaveCount(0)
  })

  test('every action in the log has a readable name in the UI language (no raw internal keys)', async ({ page, asAdmin, asNewUser }) => {
    // an action of a kind that only exists once a bank connection was added
    const { api } = await asNewUser({ path: '/' })
    await api.ok('POST', '/bank-connections', {
      bankName: 'Logbank E2E', blzCode: 12345678, finTsUrl: 'https://127.0.0.1:1/fints', username: 'u', pin: 'p', iban: 'DE89370400440532013000', accountName: 'Log E2E',
    })
    await page.context().clearCookies()
    await asAdmin('/admin?tab=log')
    await expect(page.getByText(/\d+ Einträge/)).toBeVisible()
    // the list of actions arrives with its own request, after the entries
    await expect.poll(async () => (await page.getByLabel('Aktion').locator('option').allTextContents()).length, { message: 'the actions of the filter' }).toBeGreaterThan(5)
    const options = await page.getByLabel('Aktion').locator('option').allTextContents()
    const raw = options.filter((label) => /^[A-Z][a-z]+([A-Z][a-z]+)+$/.test(label.trim()))
    expect(raw, 'actions shown with their internal key instead of a name').toEqual([])
  })
})
