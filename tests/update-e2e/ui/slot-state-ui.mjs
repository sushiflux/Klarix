// Shows the update slot as it is right now (login, Settings -> Help): prints its data-state and status text and takes a screenshot. Used to see whether a run is stuck.
//
//   node ui/slot-state-ui.mjs <shotPrefix>
import { execFileSync } from 'node:child_process'
import { mkdirSync, readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { openBrowser } from './browser.mjs'

const here = dirname(fileURLToPath(import.meta.url))
const root = resolve(here, '..')
const run = process.env.E2E_WORK ? resolve(process.env.E2E_WORK) : join(root, '.run')
const creds = JSON.parse(readFileSync(join(run, 'creds.json'), 'utf8'))
const shots = join(run, 'shots')
mkdirSync(shots, { recursive: true })
const [prefix = 'slot'] = process.argv.slice(2)
const totp = () => execFileSync(process.execPath, [join(root, 'scripts', 'drive.ts'), 'totp'], { encoding: 'utf8' }).trim().replace(/"/g, '')
const log = (m) => { console.log(`[ui ${new Date().toISOString().slice(11, 19)}] ${m}`); ui.assertFocus(m) }
const must = (ok, m) => { if (!ok) { console.error(`[ui] FAIL: ${m}`); process.exitCode = 1; throw new Error(m) } log(`ok: ${m}`) }

const ui = await openBrowser()
const context = await ui.browser.newContext({ baseURL: ui.baseURL, locale: 'de-DE', viewport: { width: 1280, height: 900 } })
await context.addInitScript(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: ['account', 'accounts', 'admin', 'dashboard'] })))
const page = await context.newPage()
try {
  await page.goto('/login')
  await page.getByLabel('Benutzername').fill(creds.username)
  await page.getByLabel('Passwort', { exact: true }).fill(creds.password)
  await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
  const code = page.getByLabel(/Code|Authenticator/i).first()
  await code.waitFor({ timeout: 20_000 })
  await code.fill(totp())
  await page.getByRole('button', { name: /Bestätigen|Anmelden|Prüfen/ }).first().click()
  await page.locator('.cl-usergroup').waitFor({ timeout: 20_000 })

  await page.goto('/profile?tab=help')
  const slot = page.locator('.cl-update-slot')
  await page.locator('.cl-update-slot').waitFor({ timeout: 20_000 })
  await page.waitForFunction(() => document.querySelector('.cl-update-slot')?.getAttribute('data-state') !== null, null, { timeout: 20_000 })
  await page.waitForTimeout(4_000)
  const state = await page.locator('.cl-update-slot').getAttribute('data-state')
  const text = (await page.locator('.cl-update-slot').innerText()).replace(/s+/g, ' ')
  log(`slot state: ${state}; text: ${text}`)
  await page.screenshot({ path: join(shots, `${prefix}-slot.png`) })
  log('OK')
} finally {
  await ui.browser.close()
  if (await ui.finish()) process.exitCode = 3
}
