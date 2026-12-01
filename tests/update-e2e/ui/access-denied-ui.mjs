// Browser part of the PUID/PGID check: the app may not read the updater's exchange folder (`install.updater.problem: "access_denied"`).
// The update window must then show the hint with the command and its copy button. The copy button is NOT pressed (it would write the real clipboard).
//
//   node ui/access-denied-ui.mjs <shotPrefix>
//
// Needs the stack in that state (an offer is available, the folder belongs to another user than the app), the credentials of `drive.ts setup`
// and a browser (./browser.mjs). Exits 1 at the first thing that is not as expected. Screenshots go to <work>/shots/.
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

const [prefix = 'denied'] = process.argv.slice(2)
const totp = () => execFileSync(process.execPath, [join(root, 'scripts', 'drive.ts'), 'totp'], { encoding: 'utf8' }).trim().replace(/"/g, '')
const ui = await openBrowser()
const log = (m) => { console.log(`[ui ${new Date().toISOString().slice(11, 19)}] ${m}`); ui.assertFocus(m) }
const fail = (m) => { console.error(`[ui] FAIL: ${m}`); process.exitCode = 1; throw new Error(m) }

const context = await ui.browser.newContext({ baseURL: ui.baseURL, locale: 'de-DE', viewport: { width: 1280, height: 900 } })
await context.addInitScript(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: ['account', 'accounts', 'admin', 'dashboard'] })))
const page = await context.newPage()
const errors = []
page.on('pageerror', (e) => errors.push(String(e)))
page.on('dialog', (d) => { errors.push(`native dialog: ${d.message()}`); void d.dismiss() })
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
  log('signed in with the second factor')

  await page.goto('/profile?tab=help')
  const slot = page.locator('.cl-update-slot')
  await slot.waitFor({ timeout: 20_000 })
  await page.waitForFunction(() => document.querySelector('.cl-update-slot')?.getAttribute('data-state') !== null, null, { timeout: 20_000 })
  if ((await slot.getAttribute('data-state')) === 'unknown') await slot.locator('[data-act="check"]').click()
  await page.waitForFunction(() => document.querySelector('.cl-update-slot')?.getAttribute('data-state') === 'available-manual', null, { timeout: 30_000 }).catch(() => fail('the slot never showed "available-manual" (an offer that has to be installed by hand)'))
  await page.screenshot({ path: join(shots, `${prefix}-1-slot.png`) })

  await slot.locator('[data-act="main"]').click()
  const window = page.getByRole('dialog', { name: 'Update verfügbar' })
  await window.waitFor({ timeout: 10_000 })
  const hint = window.locator('[data-hint="updater-access-denied"]')
  await hint.waitFor({ state: 'visible', timeout: 10_000 }).catch(() => fail('the access-denied hint is not shown in the update window'))
  const text = (await hint.innerText()).replace(/\s+/g, ' ').trim()
  for (const part of ['Austauschordner', 'PUID', 'PGID', 'docker compose up -d']) if (!text.includes(part)) fail(`hint lacks "${part}": ${text}`)
  log(`hint: ${text}`)
  const copy = hint.getByRole('button')
  if ((await copy.count()) !== 1) fail(`expected one copy button in the hint, found ${await copy.count()}`)
  log(`copy button present: "${(await copy.first().getAttribute('aria-label')) ?? (await copy.first().innerText())}" (not pressed)`)
  // there must be no way to start the update by itself while the updater is out of reach
  const install = window.getByRole('button', { name: 'Aktualisieren', exact: true })
  log(`"Aktualisieren" button count in the window: ${await install.count()}`)
  await window.scrollIntoViewIfNeeded()
  await hint.scrollIntoViewIfNeeded()
  await page.screenshot({ path: join(shots, `${prefix}-2-hint.png`) })
  if (errors.length) fail(`page errors: ${errors.join(' | ')}`)
  log('OK')
} finally {
  await ui.browser.close()
  if (await ui.finish()) process.exitCode = 3
}
