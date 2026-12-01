// The pages after a run that did not succeed, for any error code: the "i" carries the warning triangle, the slot says "Update fehlgeschlagen", the update window
// shows the complete message with the expected code. Unlike rollback-ui.mjs (health timeout, with the copy check) this one is generic and never presses Copy.
//
//   node ui/failed-run-ui.mjs <errorCode> <shotPrefix>          e.g. updater.interrupted
//
// Needs the stack in that state, the credentials of `drive.ts setup` and a browser (./browser.mjs). Exits 1 at the first thing that is not as expected.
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
const [errorCode, prefix = 'failed'] = process.argv.slice(2)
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
  await page.waitForFunction(() => document.querySelector('.cl-update-slot')?.getAttribute('data-state') === 'rolled-back', null, { timeout: 30_000 })
  const info = page.locator('[data-hint="info"]')
  must((await info.getAttribute('data-mark')) === 'warn', 'the "i" carries the warning triangle')
  must((await info.getAttribute('aria-label')) === 'Info · Update fehlgeschlagen, alte Version wiederhergestellt', 'tooltip of the "i" names the failure and the restore')
  must(/^Update fehlgeschlagen · v\S+ läuft wieder$/.test((await slot.locator('.cl-update-slot-st').innerText()).trim()), 'slot status says the old version runs again')
  await page.screenshot({ path: join(shots, `${prefix}-1-slot.png`) })

  await slot.locator('[data-act="main"]').click()
  const window = page.getByRole('dialog', { name: 'Update fehlgeschlagen' })
  await window.waitFor({ timeout: 10_000 })
  const notice = window.locator('.cl-notice--error')
  const text = (await notice.innerText()).replace(/\s+/g, ' ')
  must(text.includes(errorCode), `the notice names the code ${errorCode}`)
  log(`notice: ${text}`)
  must(!/\.\.\.|…$/.test(text.trim()), 'the message is not cut off')
  await page.screenshot({ path: join(shots, `${prefix}-2-window.png`) })
  log('OK')
} finally {
  await ui.browser.close()
  if (await ui.finish()) process.exitCode = 3
}
