// Case 1: first start with an empty data folder. The page offers the first-account setup (no setup code anywhere), creating it signs in as
// administrator, and the page is the program's shell: title bar with the wordmark and the three window buttons, nothing about a "server".
import { existsSync } from 'node:fs'
import { join } from 'node:path'
import { ADMIN } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount } from '../support/ui.ts'
import { test } from '@playwright/test'
import { visibleWindows, WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW } from '../support/watcher.ts'
import { runEnv } from '../support/config.ts'

test.describe.serial('first start', () => {
  const suite = useProgram()

  test('an empty data folder shows the first-account setup, without a setup code', async () => {
    const { page, program } = suite
    await step('the setup form is there', async () => {
      await expect(page.getByRole('heading', { name: 'Willkommen bei Klarix' })).toBeVisible()
      await expect(page.getByLabel('Benutzername')).toBeVisible()
      await expect(page.getByLabel('Passwort', { exact: true })).toBeVisible()
      await expect(page.getByLabel('Passwort wiederholen')).toBeVisible()
      await expect(page.getByRole('button', { name: 'Einrichten und anmelden' })).toBeVisible()
    })
    await step('no setup code field, hint or file; nothing mentions a server', async () => {
      await expect(page.getByLabel('Setup-Code')).toHaveCount(0)
      await expect(page.getByText(/Setup-Code|setup-code/i)).toHaveCount(0)
      expect(existsSync(join(program.dataDir, 'setup-code.txt'))).toBe(false)
      expect(await page.locator('body').innerText()).not.toMatch(/server/i)
    })
    await step('the sign-in page has the frame strip with the three window buttons', async () => {
      await expect(page.locator('html')).toHaveAttribute('data-shell', 'desktop')
      const group = page.getByRole('group', { name: 'Fenster' })
      await expect(group.getByRole('button')).toHaveText(['', '', ''])
      await expect(group.getByRole('button', { name: 'Minimieren' })).toBeVisible()
      await expect(group.getByRole('button', { name: 'Maximieren' })).toBeVisible()
      await expect(group.getByRole('button', { name: 'Schließen' })).toBeVisible()
    })
  })

  test('the first account becomes the administrator and is signed in', async () => {
    const { page, program } = suite
    await step('create the first account', () => createFirstAccount(page, ADMIN))
    await step('signed in as administrator, shell of the program', async () => {
      await expect(page).toHaveURL(/\/$/)
      await expect(page.locator('html')).toHaveAttribute('data-shell', 'desktop')
      await expect(page.getByRole('button', { name: new RegExp(ADMIN.username) })).toBeVisible()
      // the administrator has the administration entry
      await expect(page.locator('.cl-topbar').getByRole('link', { name: 'App-Administration' })).toBeVisible()
      // the edition answer of the program itself
      const version = await page.evaluate(async () => (await fetch('/api/version')).json() as Promise<{ edition: string; passkeys: boolean }>)
      expect(version.edition).toBe('desktop')
      expect(existsSync(join(program.dataDir, 'setup-code.txt'))).toBe(false)
    })
    await step('title bar: wordmark and the three window buttons, one window on the second monitor', async () => {
      await expect(page.getByRole('img', { name: 'Klarix' }).first()).toBeVisible()
      const group = page.getByRole('group', { name: 'Fenster' })
      await expect(group.getByRole('button')).toHaveCount(3)
      await expect(group.getByRole('button', { name: 'Minimieren' })).toBeVisible()
      await expect(group.getByRole('button', { name: 'Maximieren' })).toBeVisible()
      await expect(group.getByRole('button', { name: 'Schließen' })).toBeVisible()
      // the title bar is the top bar: window buttons at its right end
      const bar = await page.locator('.cl-topbar').boundingBox()
      const close = await group.getByRole('button', { name: 'Schließen' }).boundingBox()
      expect(bar && close && close.x + close.width <= bar.x + bar.width + 0.5 && close.y >= bar.y - 0.5).toBe(true)
    })
    await step('no page of the signed-in shell says "server"', async () => {
      for (const path of ['/', '/accounts', '/profile', '/admin']) {
        await page.goto(`${suite.program.origin}${path}`)
        await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
        expect(await page.locator('body').innerText(), `page ${path}`).not.toMatch(/\bserver\b/i)
      }
    })
    await step('exactly one visible window of the program, inactive, on the chosen monitor', async () => {
      await expect.poll(() => visibleWindows().length).toBe(1)
      const [window] = visibleWindows()
      expect(window!.monitor).toBe(runEnv().monitor)
      expect(window!.exStyle & WS_EX_NOACTIVATE, 'window can never be activated').not.toBe(0)
      expect(window!.exStyle & WS_EX_TOOLWINDOW, 'no taskbar button').not.toBe(0)
    })
  })
})
