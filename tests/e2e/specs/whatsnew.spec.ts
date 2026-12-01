// "What's new": opens once by itself for a user who has not seen the running version, marks it as seen on close, never comes back by itself,
// follows the UI language, shows the admin block to administrators only. It shows only the entry of the running version; the older entries are behind
// "Alle Änderungen anzeigen" (the same dialog the update window uses), which opens on request from "Hilfe und Info" as well.
// The backend of the suite runs with a fixed version (v2026.11.12) and a fixed changelog (fixtures/), so the content is known.
import { ApiClient } from '../support/api.ts'
import { sql } from '../support/db.ts'
import { expect, test } from '../support/test.ts'

const dialog = (page: import('@playwright/test').Page) => page.getByRole('dialog', { name: /Was ist neu|What's new/ })
const seenVersion = async (userId: number) => (await sql<{ WhatsNewSeenVersion: string | null }>('select "WhatsNewSeenVersion" from "Users" where "Id" = $1', [userId]))[0].WhatsNewSeenVersion

test.describe("What's new", () => {
  test('opens once by itself, is marked as seen on close and does not come back after F5', async ({ page, newUser }) => {
    const user = await newUser()
    // an account from before the feature: nothing seen yet
    await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [user.userId])

    await page.goto('/login')
    await page.getByLabel('Benutzername').fill(user.username)
    await page.getByLabel('Passwort', { exact: true }).fill(user.password)
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()

    await expect(dialog(page)).toBeVisible()
    await expect(dialog(page)).toContainText('v2026.11.12')
    // only the newest entry for such an account, open, German, with the word of the category (never colour alone)
    await expect(dialog(page)).toContainText('Das Dashboard zeigt eine neue Testkarte.')
    await expect(dialog(page)).toContainText('Neu')
    await expect(dialog(page)).toContainText('Sicherheit')
    await expect(dialog(page)).not.toContainText('Für Admins')
    await expect(dialog(page)).not.toContainText('E2E-Fixture-Eintrag nur für Administratoren.')
    // only the running version: no list of older entries, but the way to them
    await expect(dialog(page)).not.toContainText('E2E-Fixture: der erste Eintrag des Changelogs.')
    await expect(dialog(page).locator('.cl-whatsnew-entry-head')).toHaveCount(0)
    await expect(dialog(page).getByRole('button', { name: 'Alle Änderungen anzeigen' })).toBeVisible()
    expect(await seenVersion(user.userId)).toBeNull()

    await dialog(page).getByRole('button', { name: 'Schließen', exact: true }).last().click()
    await expect(dialog(page)).toBeHidden()
    await expect.poll(() => seenVersion(user.userId)).toBe('v2026.11.12')

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(dialog(page)).toHaveCount(0)
  })

  test('Esc closes it and counts as seen', async ({ page, newUser, signIn }) => {
    const user = await newUser()
    await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [user.userId])
    await signIn(user, '/')
    await expect(dialog(page)).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(dialog(page)).toBeHidden()
    await expect.poll(() => seenVersion(user.userId)).toBe('v2026.11.12')
  })

  test.describe('English', () => {
    test.use({ locale: 'en-GB' })

    test('follows the UI language', async ({ page, newUser, signIn }) => {
      const user = await newUser()
      await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [user.userId])
      await signIn(user, '/')
      await expect(dialog(page)).toBeVisible()
      await expect(dialog(page)).toContainText('E2E fixture entry: the dashboard shows a new test card.')
      await expect(dialog(page)).toContainText('Security')
    })
  })

  test('administrators see the block for admins, normal users do not', async ({ page, newUser, signIn }) => {
    const admin = await newUser({ role: 'Administrator' })
    await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [admin.userId])
    await signIn(admin, '/')
    await expect(dialog(page)).toBeVisible()
    await expect(dialog(page).getByRole('heading', { name: 'Für Admins' })).toBeVisible()
    await expect(dialog(page)).toContainText('E2E-Fixture-Eintrag nur für Administratoren.')
  })

  test('on request only the running version opens from "Hilfe und Info"; the history is behind "Alle Änderungen anzeigen" and marks nothing as seen', async ({ page, newUser, signIn }) => {
    const user = await newUser()
    // the layout asks the server once after it appeared (nothing to show for this account); only then the account becomes "unseen",
    // so the dialog below can only come from the click
    const asked = page.waitForResponse((r) => r.url().endsWith('/api/whats-new'))
    await signIn(user, '/profile?tab=help')
    await asked
    await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [user.userId])
    await expect(page.getByRole('heading', { name: 'Über Klarix', level: 2 })).toBeVisible()
    await expect(dialog(page)).toHaveCount(0)

    await page.getByRole('button', { name: 'Neuigkeiten anzeigen' }).click()
    const whatsNew = dialog(page)
    await expect(whatsNew).toBeVisible()
    await expect(whatsNew).toContainText('v2026.11.12')
    await expect(whatsNew).toContainText('Das Dashboard zeigt eine neue Testkarte.')
    // flat: the entry of the running version, not a list of versions to unfold
    await expect(whatsNew.locator('.cl-whatsnew-entry-head')).toHaveCount(0)
    await expect(whatsNew).not.toContainText('E2E-Fixture: der erste Eintrag des Changelogs.')

    // the history: the same dialog the update window opens, newest entry open, older ones unfold on click
    await whatsNew.getByRole('button', { name: 'Alle Änderungen anzeigen' }).click()
    const all = page.getByRole('dialog', { name: 'Alle Änderungen' })
    await expect(all).toBeVisible()
    await expect(all.locator('.cl-whatsnew-entry-version')).toHaveText(['v2026.11.12', 'v2026.11.1'])
    await expect(all.getByText('Das Dashboard zeigt eine neue Testkarte.')).toBeVisible()
    await all.getByRole('button', { name: /v2026.11.1$/ }).click()
    await expect(all.getByText('E2E-Fixture: der erste Eintrag des Changelogs.')).toBeVisible()
    await all.getByRole('button', { name: 'Schließen', exact: true }).last().click()
    await expect(all).toBeHidden()
    await expect(whatsNew).toBeVisible()

    await whatsNew.getByRole('button', { name: 'Schließen', exact: true }).last().click()
    await expect(whatsNew).toBeHidden()
    expect(await seenVersion(user.userId)).toBeNull()
  })

  test('the API: the entry of the running version only, the history on request (limit=0 is all), bad limits name the field', async ({ api, newUser, clientIp }) => {
    const user = await newUser()
    await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [user.userId])
    await api.login(user.username, user.password)

    const current = (await api.call('GET', '/whats-new')).body
    expect(current.autoOpen).toBe(true)
    expect(current.entries.map((e: { version: string }) => e.version)).toEqual(['v2026.11.12'])

    const versions = async (limit: string) => (await api.call('GET', '/whats-new/history?limit=' + limit)).body.entries.map((e: { version: string }) => e.version)
    expect(await versions('0')).toEqual(['v2026.11.12', 'v2026.11.1'])
    expect(await versions('1')).toEqual(['v2026.11.12'])
    expect(await versions('100')).toEqual(['v2026.11.12', 'v2026.11.1'])
    // the history never marks anything as seen and never opens by itself
    expect((await api.call('GET', '/whats-new/history?limit=0')).body.autoOpen).toBe(false)
    expect((await api.call('GET', '/whats-new')).body.autoOpen).toBe(true)

    for (const limit of ['101', '-1', 'abc', '']) {
      const answer = await api.call('GET', '/whats-new/history?limit=' + limit)
      expect(answer.status, 'limit=' + limit).toBe(400)
      expect(answer.body.code).toBe('validation_failed')
      expect(Object.keys(answer.body.fields), 'limit=' + limit).toEqual(['limit'])
    }
    // for everybody, not only for administrators
    expect((await api.call('GET', '/whats-new/history?limit=0')).status).toBe(200)
    // and only signed in
    expect((await new ApiClient(clientIp).call('GET', '/whats-new/history?limit=0')).status).toBe(401)
  })

})
