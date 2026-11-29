// "What's new": opens once by itself for a user who has not seen the running version, marks it as seen on close, never comes back by itself,
// follows the UI language, shows the admin block to administrators only, and the history opens on request from the About page.
// The backend of the suite runs with a fixed version (v2026.11.12) and a fixed changelog (fixtures/), so the content is known.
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

  test('on request the history opens from the About page, lists older entries and marks nothing as seen', async ({ page, newUser, signIn }) => {
    const user = await newUser()
    // the layout asks the server once after it appeared (nothing to show for this account); only then the account becomes "unseen",
    // so the dialog below can only come from the click
    const asked = page.waitForResponse((r) => r.url().endsWith('/api/whats-new'))
    await signIn(user, '/profile?tab=help')
    await asked
    await sql('update "Users" set "WhatsNewSeenVersion" = null where "Id" = $1', [user.userId])
    await expect(page.getByRole('heading', { name: 'Über Klarix', level: 2 })).toBeVisible()
    await expect(dialog(page)).toHaveCount(0)

    await page.getByRole('button', { name: 'Neuigkeiten anzeigen' }).or(page.getByRole('link', { name: 'Neuigkeiten anzeigen' })).click()
    await expect(dialog(page)).toBeVisible()
    await expect(dialog(page).getByRole('button', { name: /v2026\.11\.12/ })).toBeVisible()
    await expect(dialog(page).getByRole('button', { name: /v2026\.11\.1$/ })).toBeVisible()
    // the older entry unfolds on click
    await dialog(page).getByRole('button', { name: /v2026\.11\.1$/ }).click()
    await expect(dialog(page)).toContainText('E2E-Fixture: der erste Eintrag des Changelogs.')
    await dialog(page).getByRole('button', { name: 'Schließen', exact: true }).last().click()
    await expect(dialog(page)).toBeHidden()
    expect(await seenVersion(user.userId)).toBeNull()
  })
})
