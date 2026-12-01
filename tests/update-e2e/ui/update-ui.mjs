// The browser part of the update end-to-end test: one real one-click update through the pages, the way an administrator does it.
// Needs the stack (scripts/stack.sh up), the credentials of `drive.ts setup` and a browser (./browser.mjs: a visible window on the second monitor on a Windows desktop,
// otherwise the Playwright container klarix-upd-e2e-pw on port 5328; E2E_HEADLESS=1 forces the container).
//
//   node ui/update-ui.mjs <fromVersion> <toVersion> <shotPrefix>
//
// Prints one line per checkpoint and exits 1 at the first thing that is not as expected. Screenshots go to .run/shots/.
import { execFileSync } from 'node:child_process'
import { mkdirSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { openBrowser } from './browser.mjs'
import { readFileSync } from 'node:fs'

const here = dirname(fileURLToPath(import.meta.url))
const root = resolve(here, '..')
const run = process.env.E2E_WORK ? resolve(process.env.E2E_WORK) : join(root, '.run')
const creds = JSON.parse(readFileSync(join(run, 'creds.json'), 'utf8'))
const shots = join(run, 'shots')
mkdirSync(shots, { recursive: true })

const [from, to, prefix = 'update'] = process.argv.slice(2)
const totp = () => execFileSync(process.execPath, [join(root, 'scripts', 'drive.ts'), 'totp'], { encoding: 'utf8' }).trim().replace(/"/g, '')
const log = (m) => {
  console.log(`[ui ${new Date().toISOString().slice(11, 19)}] ${m}`)
  ui.assertFocus(m)
}
const fail = (m) => { console.error(`[ui] FAIL: ${m}`); process.exitCode = 1; throw new Error(m) }
const expectText = async (locator, text, what, timeout = 20_000) => {
  try { await locator.waitFor({ state: 'visible', timeout }) } catch { fail(`${what}: not visible`) }
  const got = (await locator.innerText()).replace(/\s+/g, ' ').trim()
  if (!(text instanceof RegExp ? text.test(got) : got.includes(text))) fail(`${what}: "${got}" does not match ${text}`)
  log(`${what}: ${got}`)
}

// visible on the second monitor (default on a Windows desktop) or headless in the container: ./browser.mjs
const ui = await openBrowser()
const { browser } = ui
const context = await browser.newContext({ baseURL: ui.baseURL, locale: 'de-DE', viewport: { width: 1280, height: 900 } })
await context.addInitScript(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: ['account', 'accounts', 'admin', 'dashboard'] })))
const page = await context.newPage()
const errors = []
page.on('pageerror', (e) => errors.push(String(e)))
page.on('dialog', (d) => { errors.push(`native dialog: ${d.message()}`); void d.dismiss() })
try {
  // sign in with the second factor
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

  // the slot offers the update
  await page.goto('/profile?tab=help')
  const slot = page.locator('.cl-update-slot')
  await slot.waitFor({ timeout: 20_000 })
  // The server's first automatic check runs 30 s after its start; before that (or when the page was loaded just before) the slot honestly says
  // "not checked yet": then the administrator clicks "Nach Updates suchen".
  await page.waitForFunction(() => document.querySelector('.cl-update-slot')?.getAttribute('data-state') !== null, null, { timeout: 20_000 })
  if ((await slot.getAttribute('data-state')) === 'unknown') {
    log('slot says "unknown": clicking "Nach Updates suchen"')
    await slot.locator('[data-act="check"]').click()
  }
  await page.waitForFunction(() => document.querySelector('.cl-update-slot')?.getAttribute('data-state') === 'available', null, { timeout: 30_000 }).catch(() => fail('the slot never showed "available"'))
  await expectText(slot.locator('.cl-update-slot-st'), `Update verfügbar · ${to}`, 'slot status')
  await expectText(page.locator('[data-hint="info"]'), /.*/, 'info button label present')
  const label = await page.locator('[data-hint="info"]').getAttribute('aria-label')
  if (label !== 'Info · Update verfügbar') fail(`info label is "${label}"`)
  log(`info icon: ${label}`)
  await page.screenshot({ path: join(shots, `${prefix}-1-slot.png`) })

  // window, confirm, step-up
  await slot.locator('[data-act="main"]').click()
  const window = page.getByRole('dialog', { name: 'Update verfügbar' })
  await expectText(window, from, 'window shows the installed version')
  await expectText(window, to, 'window shows the new version')
  await page.screenshot({ path: join(shots, `${prefix}-2-window.png`) })
  await window.getByRole('button', { name: 'Aktualisieren', exact: true }).click()
  const confirm = page.getByRole('alertdialog', { name: 'Klarix jetzt aktualisieren?' })
  await expectText(confirm, 'Geht etwas schief', 'confirm dialog')
  await confirm.getByRole('button', { name: 'Aktualisieren', exact: true }).click()
  const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
  await stepUp.waitFor({ timeout: 10_000 })
  await stepUp.getByLabel('Dein Passwort').fill(creds.password)
  await stepUp.getByLabel(/Code aus der Authenticator-App/).fill(totp())
  await page.screenshot({ path: join(shots, `${prefix}-3-stepup.png`) })
  await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
  log('step-up confirmed, update requested')

  // progress, restart, reconnect, reload: the page ends on the result
  const seen = new Set()
  const started = Date.now()
  let reloads = 0
  page.on('framenavigated', (f) => { if (f === page.mainFrame()) reloads += 1 })
  while (Date.now() - started < 12 * 60_000) {
    const state = await page.locator('.cl-update-slot').first().getAttribute('data-state', { timeout: 2_000 }).catch(() => 'unreachable')
    if (state && !seen.has(state)) { seen.add(state); log(`slot state: ${state}`); await page.screenshot({ path: join(shots, `${prefix}-4-${state}.png`) }).catch(() => {}) }
    if (state === 'succeeded') break
    if (['not-installed', 'rolled-back', 'rollback-failed'].includes(state)) fail(`the update ended in ${state}`)
    await new Promise((r) => setTimeout(r, 1500))
  }
  if (!seen.has('succeeded')) fail('no "succeeded" state within 12 minutes')
  log(`states seen: ${[...seen].join(', ')}; page navigations: ${reloads}`)
  await expectText(page.locator('.cl-update-slot .cl-update-slot-st'), `Aktualisiert auf ${to}`, 'slot after the update')
  const badge = await page.locator('[data-hint="info"]').getAttribute('aria-label')
  if (badge !== 'Info') fail(`info label after the update is "${badge}"`)
  // "What's new" opens by itself for the new version (a user who has not seen it)
  const whatsNew = page.getByRole('dialog', { name: /Was ist neu/ })
  const opened = await whatsNew.waitFor({ timeout: 15_000 }).then(() => true, () => false)
  log(`What's new opened by itself: ${opened}`)
  await page.screenshot({ path: join(shots, `${prefix}-5-result.png`) })
  if (errors.length) fail(`page errors: ${errors.join(' | ')}`)
  log('OK')
} finally {
  await browser.close()
  // a script that changed the foreground fails even when its checks passed
  if (await ui.finish()) process.exitCode = 3
}
