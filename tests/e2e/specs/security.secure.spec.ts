// Passkeys: adding and removing one asks for step-up (password). WebAuthn only exists in a secure context, so this spec runs in the project
// "secure" (the same app under localhost, see scripts/config.ts) and answers the browser's ceremony with Chromium's virtual authenticator
// (DevTools protocol WebAuthn domain), so no real key is needed.
import { ADMIN } from '../scripts/config.ts'
import { ApiClient, adminClient, nextClientIp } from '../support/api.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice } from '../support/ui.ts'
import { randomPassword, wrongPassword } from '../support/secrets.ts'

test.describe('passkeys ask for step-up', () => {
  test('adding a passkey needs the password first (cancel does nothing), removing one needs it again after a reload', async ({ page, context, newUser, signIn }) => {
    const user = await newUser()
    const { api } = await signIn(user, '/profile?tab=security')
    await expect(page.getByRole('heading', { name: 'Einstellungen' })).toBeVisible()

    // the browser has a (virtual) authenticator that approves every ceremony: whatever the app does reaches a working key
    const cdp = await context.newCDPSession(page)
    await cdp.send('WebAuthn.enable')
    const { authenticatorId } = await cdp.send('WebAuthn.addVirtualAuthenticator', {
      options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true },
    })
    const storedKeys = async () => (await cdp.send('WebAuthn.getCredentials', { authenticatorId })).credentials.length
    expect(await page.evaluate(() => window.isSecureContext)).toBe(true)

    // --- add ---
    await page.getByRole('button', { name: 'Hinzufügen', exact: true }).click()
    const addDialog = page.getByRole('dialog', { name: 'Sicherheitsschlüssel oder Passkey hinzufügen' })
    await addDialog.getByLabel('Name (optional)').fill('E2E Schlüssel')
    await addDialog.getByRole('button', { name: 'Passkey hinzufügen', exact: true }).click()

    // the step-up dialog comes first; there is no authenticator code field (the account has no authenticator app)
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await expect(stepUp.getByLabel('Code aus der Authenticator-App')).toHaveCount(0)
    expect(await storedKeys()).toBe(0)

    // cancelling changes nothing and shows no error
    await stepUp.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(stepUp).toBeHidden()
    await expect(errorNotice(addDialog)).toHaveCount(0)
    expect(await storedKeys()).toBe(0)
    expect(await api.ok('GET', '/profile/webauthn')).toEqual([])

    // a wrong password is answered in the dialog and creates nothing
    await addDialog.getByRole('button', { name: 'Passkey hinzufügen', exact: true }).click()
    await expect(stepUp).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(wrongPassword())
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(stepUp.locator('.cl-field-message-text')).toBeVisible()
    expect(await storedKeys()).toBe(0)

    // the right password: begin and complete run under the one token, the virtual authenticator answers the ceremony
    await stepUp.getByLabel('Dein Passwort').fill(user.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(addDialog).toBeHidden()
    const row = page.locator('.cl-set-row', { hasText: 'E2E Schlüssel' })
    await expect(row).toBeVisible()
    await expect(row).toContainText('Passkey')
    expect(await storedKeys()).toBe(1)
    const credentials = await api.ok<{ id: number; name: string; isDiscoverable: boolean }[]>('GET', '/profile/webauthn')
    expect(credentials).toHaveLength(1)
    expect(credentials[0]).toMatchObject({ name: 'E2E Schlüssel', isDiscoverable: true })

    // at API level: removing without a step-up token is refused, an unknown id is a 404, the passkey stays
    const withoutToken = await api.call('DELETE', `/profile/webauthn/${credentials[0].id}`)
    expect(withoutToken.status).toBe(403)
    expect(withoutToken.body.code).toBe('auth.step_up_required')
    const unknown = await api.call('DELETE', '/profile/webauthn/999999', undefined, await api.withStepUp(user.password))
    expect(unknown.status).toBe(404)
    expect(await api.ok('GET', '/profile/webauthn')).toHaveLength(1)

    // --- remove ---
    // a reload drops the cached step-up token of the page (it lives in memory only): removing asks for the password again
    await page.reload()
    await expect(row).toBeVisible()
    await page.getByRole('button', { name: 'Schlüssel „E2E Schlüssel“ entfernen' }).click()
    const confirm = page.getByRole('alertdialog', { name: 'Schlüssel entfernen?' })
    await expect(confirm).toBeVisible()
    await confirm.getByRole('button', { name: 'Entfernen' }).click()
    await expect(stepUp).toBeVisible()
    // still there while the password has not been given
    expect(await api.ok('GET', '/profile/webauthn')).toHaveLength(1)
    await stepUp.getByLabel('Dein Passwort').fill(user.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(row).toHaveCount(0)
    expect(await api.ok('GET', '/profile/webauthn')).toEqual([])
  })

  test('an administrator resetting the password of a user removes the passkeys of that user', async ({ page, context, newUser, signIn }) => {
    const user = await newUser()
    const { api } = await signIn(user, '/profile?tab=security')
    const cdp = await context.newCDPSession(page)
    await cdp.send('WebAuthn.enable')
    await cdp.send('WebAuthn.addVirtualAuthenticator', {
      options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true },
    })
    await page.getByRole('button', { name: 'Hinzufügen', exact: true }).click()
    await page.getByRole('dialog', { name: 'Sicherheitsschlüssel oder Passkey hinzufügen' }).getByRole('button', { name: 'Sicherheitsschlüssel hinzufügen', exact: true }).click()
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await stepUp.getByLabel('Dein Passwort').fill(user.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(page.getByRole('button', { name: /^Schlüssel .* entfernen$/ })).toHaveCount(1)
    const [key] = await api.ok<{ id: number; isDiscoverable: boolean }[]>('GET', '/profile/webauthn')
    expect(key.isDiscoverable).toBe(false) // a plain security key, not a passkey

    // the administrator resets the password (account recovery): every passkey and security key goes with it
    const admin = await adminClient(test.info().parallelIndex)
    const headers = await admin.withStepUp(ADMIN.password)
    const replacement = randomPassword()
    await admin.ok('PUT', `/users/${user.userId}/password`, { newPassword: replacement }, headers)

    // the session of the user ended, so the list is read through a new sign-in
    const again = new ApiClient(nextClientIp(test.info().parallelIndex))
    await again.login(user.username, replacement)
    expect(await again.ok('GET', '/profile/webauthn')).toEqual([])
  })
})
