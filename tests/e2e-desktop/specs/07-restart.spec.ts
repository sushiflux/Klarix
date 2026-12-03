// Case 7: a restart on the same data folder. Everything is still there (accounts, users, the stable address of the program), the secrets stored
// with Windows' DPAPI (klarix-secrets.dat) are read back: a token issued before the restart is still valid, and signing in works.
import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { test } from '@playwright/test'
import { ADMIN, SECOND_USER } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount, signIn, signOut, windowButton } from '../support/ui.ts'

test.describe.serial('restart', () => {
  const suite = useProgram()
  let originBefore = ''
  let tokenBefore = ''

  test('create data, then close the program', async () => {
    const { page, program } = suite
    await step('first account and a second user', async () => {
      await createFirstAccount(page, ADMIN)
      await page.goto(`${program.origin}/admin?tab=users`)
      await page.getByRole('button', { name: 'Neuer Benutzer' }).click()
      const dialog = page.getByRole('dialog', { name: 'Neuer Benutzer' })
      await dialog.getByLabel('Benutzername').fill(SECOND_USER.username)
      await dialog.getByLabel('Passwort', { exact: true }).fill(SECOND_USER.password)
      await dialog.getByRole('switch', { name: 'Passwort bei der ersten Anmeldung ändern' }).click()
      await dialog.getByRole('button', { name: 'Erstellen' }).click()
      const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
      await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
      await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
      await expect(page.getByRole('button', { name: `Benutzer „${SECOND_USER.username}“ bearbeiten` })).toBeVisible()
    })
    await step('remember the address and the token of this run; the secrets are on disk and encrypted', async () => {
      originBefore = program.origin
      tokenBefore = await page.evaluate(() => localStorage.getItem('klarix_token') ?? '')
      expect(tokenBefore).not.toBe('')
      const secrets = readFileSync(join(suite.dataDir, 'keys', 'klarix-secrets.dat'))
      // a Windows DPAPI blob: its fixed header (version 1, provider GUID df9d8cd0-1501-11d1-8c7a-00c04fc297eb), no readable secret
      expect(secrets.subarray(0, 20).toString('hex')).toBe('01000000d08c9ddf0115d1118c7a00c04fc297eb')
      // the data protection keys are encrypted at rest as well
      const keyFiles = readdirSync(join(suite.dataDir, 'keys')).filter((f) => /^key-.*\.xml$/.test(f))
      expect(keyFiles.length).toBeGreaterThan(0)
      for (const file of keyFiles) expect(readFileSync(join(suite.dataDir, 'keys', file), 'utf8')).toContain('<encryptedSecret')
    })
    await step('close the program with its button', async () => {
      await windowButton(page, 'close').click({ timeout: 5000, noWaitAfter: true }).catch(() => {})
      expect(await program.waitForExit(15_000), 'the program ended').toBe(true)
      await program.disconnect()
    })
  })

  test('the restarted program has the same data and the same secrets', async () => {
    const program = await suite.restart()
    const { page } = suite
    await step('the address is the same as before (port stored per data folder)', async () => {
      expect(program.origin).toBe(originBefore)
    })
    await step('the token of the first run is still accepted: the signing secret was read back', async () => {
      const status = await page.evaluate(async (token) => (await fetch('/api/users', { headers: { Authorization: `Bearer ${token}`, 'X-Klarix-Request': '1' } })).status, tokenBefore)
      expect(status).toBe(200)
    })
    await step('the administrator signs in again and the second user is still in the list', async () => {
      await page.goto(`${program.origin}/login`)
      // Either the stored session is still there (then sign out first) or the sign-in page shows
      await expect(page.getByRole('heading', { name: 'Willkommen zurück' }).or(page.getByRole('button', { name: 'Abmelden' }))).toBeVisible()
      if (await page.getByRole('button', { name: 'Abmelden' }).isVisible()) await signOut(page)
      await signIn(page, ADMIN)
      await page.goto(`${program.origin}/admin?tab=users`)
      await expect(page.getByRole('button', { name: `Benutzer „${SECOND_USER.username}“ bearbeiten` })).toBeVisible()
    })
    await step('the second user signs in too', async () => {
      await signOut(page)
      await signIn(page, SECOND_USER)
    })
    await step('the first-account setup is not offered again', async () => {
      const required = await page.evaluate(async () => (await (await fetch('/api/auth/setup-required')).json()) as { required: boolean })
      expect(required.required).toBe(false)
    })
  })
})
