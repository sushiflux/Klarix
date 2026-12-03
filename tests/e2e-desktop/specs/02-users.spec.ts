// Case 2: user management in the program. The administrator creates a second user, signs out, the second user signs in and sees no
// administration: no entry in the top bar or the sidebar, the route is closed and the API says no.
import { test } from '@playwright/test'
import { ADMIN, SECOND_USER } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount, signIn, signOut } from '../support/ui.ts'

test.describe.serial('users', () => {
  const suite = useProgram()

  test('the administrator creates a second user', async () => {
    const { page, program } = suite
    await step('first account', () => createFirstAccount(page, ADMIN))
    await step('open the user management', async () => {
      await page.goto(`${program.origin}/admin?tab=users`)
      await expect(page.getByRole('button', { name: 'Neuer Benutzer' })).toBeVisible()
    })
    await step('create the user in the dialog (confirming with the own password)', async () => {
      await page.getByRole('button', { name: 'Neuer Benutzer' }).click()
      const dialog = page.getByRole('dialog', { name: 'Neuer Benutzer' })
      await expect(dialog).toBeVisible()
      await dialog.getByLabel('Benutzername').fill(SECOND_USER.username)
      await dialog.getByLabel('Passwort', { exact: true }).fill(SECOND_USER.password)
      // no forced password change: the user signs in straight away
      const mustChange = dialog.getByRole('switch', { name: 'Passwort bei der ersten Anmeldung ändern' })
      await expect(mustChange).toBeChecked()
      await mustChange.click()
      await expect(mustChange).not.toBeChecked()
      await dialog.getByRole('button', { name: 'Erstellen' }).click()
      const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
      await expect(stepUp).toBeVisible()
      await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
      await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
      await expect(dialog).toBeHidden()
      await expect(page.getByRole('button', { name: `Benutzer „${SECOND_USER.username}“ bearbeiten` })).toBeVisible()
    })
  })

  test('the second user signs in and sees nothing of the administration', async () => {
    const { page, program } = suite
    await step('the administrator signs out', () => signOut(page))
    await step('the second user signs in', () => signIn(page, SECOND_USER))
    await step('no administration entry in the top bar or the sidebar', async () => {
      await expect(page.getByRole('button', { name: new RegExp(SECOND_USER.username) })).toBeVisible()
      await expect(page.getByRole('link', { name: 'App-Administration' })).toHaveCount(0)
      await expect(page.getByRole('link', { name: /Benutzer(verwaltung)?$/ })).toHaveCount(0)
      await expect(page.locator('a[href="/admin"], a[href^="/admin?"]')).toHaveCount(0)
    })
    await step('the administration route is closed', async () => {
      await page.goto(`${program.origin}/admin?tab=users`)
      // the frame stays, the content is the "No access" page (the status pages are always English)
      await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
      await expect(page.getByRole('heading', { name: 'App-Administration' })).toHaveCount(0)
      await expect(page.getByRole('button', { name: 'Neuer Benutzer' })).toHaveCount(0)
    })
    await step('the API of the administration says no to this user', async () => {
      const statuses = await page.evaluate(async () => {
        const token = localStorage.getItem('klarix_token') ?? ''
        const out: Record<string, number> = {}
        for (const path of ['/api/users', '/api/desktop']) {
          out[path] = (await fetch(path, { headers: { Authorization: `Bearer ${token}`, 'X-Klarix-Request': '1' } })).status
        }
        return out
      })
      expect(statuses['/api/users']).toBe(403)
      expect(statuses['/api/desktop']).toBe(403)
    })
  })
})
