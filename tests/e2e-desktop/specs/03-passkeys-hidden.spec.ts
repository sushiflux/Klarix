// Case 3: passkeys do not work in the program window (the page is served from the IP literal 127.0.0.1), so every passkey option is hidden:
// no passkey button on the sign-in page, no passkey section in the security settings, and the API says so (version flag, endpoints not there).
import { test } from '@playwright/test'
import { ADMIN } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount, signIn, signOut } from '../support/ui.ts'

test.describe.serial('passkeys', () => {
  const suite = useProgram()

  test('the program reports passkeys off and its passkey endpoints are not there', async () => {
    const { page } = suite
    await step('first account', () => createFirstAccount(page, ADMIN))

    await step('GET /api/version says passkeys: false', async () => {
      const version = await page.evaluate(async () => (await (await fetch('/api/version')).json()) as { edition: string; passkeys?: boolean })
      expect(version.edition).toBe('desktop')
      expect(version.passkeys).toBe(false)
    })

    await step('enrolling and signing in with a passkey answer 404 (the list of already stored keys stays readable)', async () => {
      const statuses = await page.evaluate(async () => {
        const token = localStorage.getItem('klarix_token') ?? ''
        const out: Record<string, number> = {}
        out.enrol = (await fetch('/api/profile/webauthn/register/begin', { method: 'POST', headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json', 'X-Klarix-Request': '1' }, body: '{"discoverable":true}' })).status
        out.login = (await fetch('/api/auth/login/passkey/begin', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Klarix-Request': '1' }, body: '{}' })).status
        return out
      })
      expect(statuses).toEqual({ enrol: 404, login: 404 })
    })
  })

  test('the sign-in page offers the password only, no passkey button', async () => {
    const { page } = suite
    await step('sign out', () => signOut(page))
    await step('no passkey button or word on the sign-in page', async () => {
      await expect(page.getByRole('button', { name: 'Anmelden', exact: true })).toBeVisible()
      await expect(page.getByRole('button', { name: /Passkey/i })).toHaveCount(0)
      expect(await page.locator('body').innerText()).not.toMatch(/passkey/i)
    })
  })

  test('the security settings have no passkey section', async () => {
    const { page, program } = suite
    await step('sign in again', async () => {
      await signIn(page, ADMIN)
    })
    await step('security settings: password and two-factor are there, no passkey section', async () => {
      await page.goto(`${program.origin}/profile?tab=security`)
      const twofa = page.getByRole('region', { name: 'Zwei-Faktor-Authentifizierung', exact: true })
      await expect(twofa.getByText(/^\s*(Aktiv|Nicht aktiv)\s*$/)).toBeVisible()
      // the passkey section would be drawn once its list request has been answered: let every request finish before saying it is not there
      await page.waitForLoadState('networkidle')
      await expect(page.getByRole('region', { name: 'Sicherheitsschlüssel und Passkeys' })).toHaveCount(0)
      expect(await page.locator('body').innerText()).not.toMatch(/passkey/i)
    })
  })
})
