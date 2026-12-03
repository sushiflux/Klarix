// Project "setup": the first administrator through the one-time setup code, end to end in the browser. Everything else in the suite
// signs in with this account. The code never appears in the log; it only exists in the data folder of the instance.
import { existsSync } from 'node:fs'
import { join } from 'node:path'
import { ADMIN, API_URL, readState } from '../scripts/config.ts'
import { readSetupCode } from '../support/api.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { fieldMessage, typeInto } from '../support/ui.ts'
import { filler } from '../support/secrets.ts'

test('first administrator is created with the setup code', async ({ page, request }) => {
  const required = await (await request.get(`${API_URL}/api/auth/setup-required`)).json()
  // Outside the browser the check goes straight to the API (host side)
  expect(required).toEqual({ required: true, codeRequired: true, codeFile: 'setup-code.txt' })

  await page.goto('/login')
  await expect(page.getByRole('heading', { name: 'Willkommen bei Klarix' })).toBeVisible()

  const username = page.getByLabel('Benutzername')
  const password = page.getByLabel('Passwort', { exact: true })
  const repeat = page.getByLabel('Passwort wiederholen')
  const code = page.getByLabel('Setup-Code')

  await test.step('the hint under the setup-code field says where the code is, with the file name the server reports', async () => {
    await expect(page.getByText('Den Setup-Code findest du im Log von Klarix (Docker, Unraid: Container-Log) oder in der Datei setup-code.txt im Datenordner (Docker: /data).')).toBeVisible()
  })

  await test.step('live validation: the message is there on the first keystroke, before any blur or click', async () => {
    await typeInto(password, filler(1))
    await expect(fieldMessage(page, 'password')).toContainText('Zu kurz: 1 von mindestens 8 Zeichen.')
    await typeInto(repeat, 'b')
    await expect(fieldMessage(page, 'repeat')).toContainText('Stimmt nicht')
    await password.fill('')
    await expect(fieldMessage(page, 'password')).toContainText('Pflichtfeld')
  })

  await test.step('a wrong setup code is answered at the field and does not use up the real one', async () => {
    await username.fill(ADMIN.username)
    await password.fill(ADMIN.password)
    await repeat.fill(ADMIN.password)
    await code.fill('AAAA-AAAA-AAAA-AAAA-AAAA-AAAA-AAAA-AAAA')
    await page.getByRole('button', { name: 'Einrichten und anmelden' }).click()
    await expect(fieldMessage(page, 'setupCode')).not.toBeEmpty()
    await expect(page).toHaveURL(/\/login/)
    // the answer disappears the moment the value is edited
    await code.pressSequentially('X')
    await expect(fieldMessage(page, 'setupCode')).toBeEmpty()
  })

  await test.step('a user name with letters of two scripts is answered at the user name field, with the right code, does not use it up and moves nothing', async () => {
    // Latin "p", Cyrillic "a" (U+0430, looks like the Latin one), Latin "ul"
    const mixed = `p${String.fromCharCode(0x430)}ul-admin`
    // the answer is a 400 before anything is created, so the one-time setup stays available; measured at desktop width and at the narrowest one
    for (const width of [1280, 360]) {
      await page.setViewportSize({ width, height: width === 360 ? 740 : 900 })
      await username.fill(mixed)
      await code.fill(readSetupCode())
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const idle = await snapshot(page)
      await page.getByRole('button', { name: 'Einrichten und anmelden' }).click()
      await expect(fieldMessage(page, 'username')).not.toBeEmpty()
      await expect(fieldMessage(page, 'setupCode')).toBeEmpty()
      await expect(page).toHaveURL(/\/login/)
      expectNothingMoved(idle, await snapshot(page), `setup at ${width} px: mixed-scripts message at the user name field`)
      // the answer disappears the moment the value is edited
      await username.pressSequentially('x')
      await expect(fieldMessage(page, 'username')).toBeEmpty()
      expectNothingMoved(idle, await snapshot(page), `setup at ${width} px: the message is gone when the name is edited`)
    }
    await page.setViewportSize({ width: 1280, height: 900 })
  })

  await test.step('the right code (any grouping and case) sets the instance up and signs in; the name typed in fullwidth letters is stored in its canonical form', async () => {
    // "e2e-admin" with fullwidth letters and digits (NFKC turns them back into the plain ones; the form must not be stricter than the server)
    await username.fill(ADMIN.username.replace(/[a-z0-9]/g, (c) => String.fromCharCode(c.charCodeAt(0) + 0xfee0)))
    await expect(fieldMessage(page, 'username')).toBeEmpty()
    await code.fill(readSetupCode().replace(/-/g, ' ').toLowerCase())
    await page.getByRole('button', { name: 'Einrichten und anmelden' }).click()
    await expect(page).toHaveURL(/\/$/)
    await expect(page.getByRole('button', { name: /e2e-admin/ })).toBeVisible()
  })

  await expect.poll(() => existsSync(join(readState().dataDir, 'setup-code.txt')), { message: 'the setup code file is deleted after the setup' }).toBe(false)
  const after = await (await request.get(`${API_URL}/api/auth/setup-required`)).json()
  expect(after.required).toBe(false)
})
