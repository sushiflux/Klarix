// Case 4: the administration of the program. The tab "Programm" replaces the tab "Server"; it names the real data and log folder of this run and
// the Updates card says that this copy is not installed (a folder copy cannot update itself) without showing an error.
import { join, resolve } from 'node:path'
import { test } from '@playwright/test'
import { ADMIN } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount } from '../support/ui.ts'

const same = (a: string, b: string) => resolve(a).toLowerCase() === resolve(b).toLowerCase()

test.describe.serial('administration: program', () => {
  const suite = useProgram()

  test('the tab "Programm" exists and the tab "Server" does not', async () => {
    const { page, program } = suite
    await step('first account, open the administration', async () => {
      await createFirstAccount(page, ADMIN)
      await page.goto(`${program.origin}/admin`)
      await expect(page.getByRole('heading', { name: 'App-Administration' })).toBeVisible()
    })
    await step('the tabs: Programm yes, Server no', async () => {
      const tabs = page.getByRole('radiogroup', { name: 'Bereiche' })
      await expect(tabs.getByRole('radio')).toHaveText(['Module und Ankündigung', 'Sicherheit', 'System', 'Programm', 'Benutzer', 'Aktivitätslog'])
      await expect(tabs.getByRole('radio', { name: 'Server' })).toHaveCount(0)
    })
    await step('the old address of the Server tab falls back to the first tab', async () => {
      await page.goto(`${program.origin}/admin?tab=server`)
      await expect(page.getByRole('radio', { name: 'Module und Ankündigung' })).toBeChecked()
    })
    await step('the tab "Programm" opens and is kept in the address', async () => {
      await page.getByRole('radio', { name: 'Programm' }).click()
      await expect(page.getByRole('radio', { name: 'Programm' })).toBeChecked()
      expect(new URL(page.url()).searchParams.get('tab')).toBe('program')
    })
  })

  test('the data and log folder are the folders of this run', async () => {
    const { page, program } = suite
    await step('open the tab', async () => {
      await page.goto(`${program.origin}/admin?tab=program`)
      await expect(page.getByText('Datenordner', { exact: true })).toBeVisible()
    })
    await step('the folders shown are the temporary data folder and its log folder', async () => {
      const paths = page.locator('[data-fact="path"]')
      await expect(paths).toHaveCount(2)
      const [data, logs] = await paths.allInnerTexts()
      expect(same(data!, suite.dataDir), `data folder ${data} vs ${suite.dataDir}`).toBe(true)
      expect(same(logs!, join(suite.dataDir, 'logs')), `log folder ${logs}`).toBe(true)
    })
    await step('the program answers the same through its API', async () => {
      const info = await page.evaluate(async () => {
        const token = localStorage.getItem('klarix_token') ?? ''
        const response = await fetch('/api/desktop', { headers: { Authorization: `Bearer ${token}`, 'X-Klarix-Request': '1' } })
        return { status: response.status, body: (await response.json()) as { program: { dataFolder: string; logFolder: string } } }
      })
      expect(info.status).toBe(200)
      expect(same(info.body.program.dataFolder, suite.dataDir)).toBe(true)
    })
  })

  test('the Updates card says this copy is not installed, without an error', async () => {
    const { page, program } = suite
    await step('open the tab', async () => {
      await page.goto(`${program.origin}/admin?tab=program`)
      await expect(page.getByText('Datenordner', { exact: true })).toBeVisible()
    })
    await step('the Updates card shows the not-installed state', async () => {
      const card = page.locator('#updates')
      await expect(card).toBeVisible()
      await expect(card).toContainText('Diese Kopie wurde nicht mit dem Setup installiert und kann sich nicht selbst aktualisieren.')
    })
    await step('"Mit Windows starten" is off and says why', async () => {
      await expect(page.getByRole('switch', { name: 'Mit Windows starten' })).toBeDisabled()
      await expect(page.getByText('Diese Kopie wurde nicht mit dem Setup installiert, darum kann sie nicht mit Windows starten.')).toBeVisible()
    })
    await step('no error notice anywhere on the tab', async () => {
      await expect(page.locator('.cl-notice--error')).toHaveCount(0)
      await expect(page.getByRole('alert')).toHaveCount(0)
    })
  })

  test('the Updates card speaks program, not server or Docker', async () => {
    const { page, program } = suite
    await step('channel and installation rows use the program\x27s wording', async () => {
      await page.goto(`${program.origin}/admin?tab=program`)
      const card = page.locator('#updates')
      // the card is drawn before its status has arrived: wait for the status text, only then is "not there" meaningful
      await expect(card.locator('[data-fact="install"]')).toContainText('Diese Kopie wurde nicht mit dem Setup installiert und kann sich nicht selbst aktualisieren.')
      await expect(card.locator('[data-fact="channel"]')).toContainText('festgelegt durch die Installation')
      await expect(card).not.toContainText(/Image|Docker|Container|Server|Umgebung|Unraid/i)
    })
  })
})
