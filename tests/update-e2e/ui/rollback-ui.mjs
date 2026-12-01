// The browser part of the forced-rollback scenario: after a run that ended "rolled_back" the pages show the triangle, the state and the complete,
// copyable message. Needs the stack, the credentials of `drive.ts setup` and a browser (./browser.mjs: visible on the second monitor on a Windows desktop,
// otherwise the Playwright container klarix-upd-e2e-pw on port 5328; E2E_HEADLESS=1 forces the container).
//
//   node ui/rollback-ui.mjs <oldVersion> <targetVersion>
import { execFileSync } from 'node:child_process'
import { mkdirSync, readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { openBrowser, stubClipboard } from './browser.mjs'

const here = dirname(fileURLToPath(import.meta.url))
const root = resolve(here, '..')
const run = process.env.E2E_WORK ? resolve(process.env.E2E_WORK) : join(root, '.run')
const creds = JSON.parse(readFileSync(join(run, 'creds.json'), 'utf8'))
const shots = join(run, 'shots')
mkdirSync(shots, { recursive: true })
const [oldVersion, target] = process.argv.slice(2)
const totp = () => execFileSync(process.execPath, [join(root, 'scripts', 'drive.ts'), 'totp'], { encoding: 'utf8' }).trim().replace(/"/g, '')
const log = (m) => {
  console.log(`[ui ${new Date().toISOString().slice(11, 19)}] ${m}`)
  ui.assertFocus(m)
}
const must = (ok, m) => { if (!ok) { console.error(`[ui] FAIL: ${m}`); process.exitCode = 1; throw new Error(m) } log(`ok: ${m}`) }

// visible on the second monitor (default on a Windows desktop) or headless in the container: ./browser.mjs
const ui = await openBrowser()
const { browser } = ui
const context = await browser.newContext({ baseURL: ui.baseURL, locale: 'de-DE', viewport: { width: 1280, height: 900 } })
await stubClipboard(context)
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
  const status = (await slot.locator('.cl-update-slot-st').innerText()).trim()
  must(status === `Update fehlgeschlagen · ${oldVersion} läuft wieder`, `slot status: ${status}`)
  await page.screenshot({ path: join(shots, 'rb-1-slot.png') })

  await slot.locator('[data-act="main"]').click()
  const window = page.getByRole('dialog', { name: 'Update fehlgeschlagen' })
  await window.waitFor({ timeout: 10_000 })
  const notice = window.locator('.cl-notice--error')
  const text = (await notice.innerText()).replace(/\s+/g, ' ')
  must(text.includes('updater.health_timeout'), 'the notice names the code')
  must(text.includes('Die neue Version war nach 90 Sekunden nicht gesund. Die alte Version und ihre Daten wurden wiederhergestellt.'), 'the message is complete')
  await notice.getByRole('button', { name: 'Details anzeigen' }).click()
  const detail = (await notice.innerText()).replace(/\s+/g, ' ')
  must(/Protokoll des Updaters/.test(detail), 'the details carry the log of the updater')
  must(detail.includes('Datenbank-Migrationen: ja') && detail.includes('Datenbank zurückgesetzt: ja'), 'the details say migrations ran and the database was restored')
  await page.screenshot({ path: join(shots, 'rb-2-window.png') })
  await notice.getByRole('button', { name: 'Kopieren' }).click()
  // the real clipboard is never touched: the page recorded the text it would have copied (stubClipboard)
  const copied = (await page.evaluate(() => window.__copied)) ?? ''
  must(copied.includes('updater.health_timeout') && copied.includes('Protokoll des Updaters') && copied.includes(target) && /Fehler-ID: [0-9A-F]{10}/.test(copied), 'the copied report holds code, run log, versions and the error id')
  log('OK')
} finally {
  await browser.close()
  // a script that changed the foreground fails even when its checks passed
  if (await ui.finish()) process.exitCode = 3
}
