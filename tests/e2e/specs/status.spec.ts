// Status pages and the crash page. All of them are always English, whatever the UI language is; the German tests here
// prove exactly that. The 503 page (maintenance mode) changes the whole instance and lives in instance.global.spec.ts.
import { createAccount } from '../support/api.ts'
import { expect, test } from '../support/test.ts'
import { dashboardData, pasteFromClipboard } from '../support/ui.ts'

test.describe('404', () => {
  test('inside the signed-in frame: sidebar and top bar stay, the text is English although the UI is German', async ({ page, asNewUser, api }) => {
    // a user without any account is sent to the accounts page from every address that needs one, so the account comes first
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/gibt-es-nicht')
    await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible()
    await expect(page.getByText('The page you are looking for does not exist or has been moved.')).toBeVisible()
    await expect(page.getByRole('link', { name: 'Konten' })).toBeVisible()
    await page.getByRole('link', { name: 'Back to start page' }).click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  })

  test('without a session an unknown address ends on the sign-in page', async ({ page }) => {
    await page.goto('/gibt-es-nicht')
    await expect(page).toHaveURL(/\/login/)
  })

  test('an unknown API route answers JSON in the unified error shape, not the page', async ({ api }) => {
    const result = await api.call('GET', '/gibt-es-nicht')
    expect(result.status).toBe(404)
    expect(result.body.code).toBe('not_found')
    expect(result.body.message).toBeTruthy()
    expect(result.body.errorId).toMatch(/^[0-9A-F]{10}$/)
    expect(result.headers.get('cache-control')).toContain('no-store')
  })
})

test.describe('offline', () => {
  test('when the server cannot be reached a full-page notice appears and the app returns by itself', async ({ page, asNewUser }) => {
    const loaded = dashboardData(page)
    await asNewUser({ path: '/' })
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    // nothing of the dashboard may still be in flight when the server is cut off, or its failure would raise the notice before the click below
    await loaded

    await page.route('**/api/**', (route) => route.abort('connectionrefused'))
    // the next thing the app asks for fails: it checks the health endpoint, that fails too
    await page.getByRole('link', { name: 'Konten', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Server not reachable' })).toBeVisible()
    await expect(page.getByText('Klarix cannot reach its server.')).toBeVisible()

    await page.unroute('**/api/**')
    await expect(page.getByRole('heading', { name: 'Server not reachable' })).toBeHidden({ timeout: 30_000 })
  })
})

test.describe('offline during an update restart', () => {
  // While an update restarts the app every request fails on purpose; the update display (slot, "i") owns that state, so the full-page notice stays out
  // of the way. The same cut-off in any other state raises the notice (the control case below), so the quiet one is the update's doing.
  const cutOff = async (page: import('@playwright/test').Page, demo: string) => {
    await page.goto(`/profile?tab=help&updateDemo=${demo}`)
    await expect(page.locator('html')).toHaveAttribute('klarix-update-demo', demo)
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    await page.route('**/api/**', (route) => route.abort('connectionrefused'))
    // the next thing the app asks for fails. It must be something this page does itself: a link to another page would drop the demo switch from the
    // address, and with it the demo state. "Was ist neu anzeigen" asks the server for the changelog.
    await page.getByRole('button', { name: 'Was ist neu anzeigen' }).click()
  }

  test('control: with no update running the same cut-off raises the full-page notice', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    await cutOff(page, 'available')
    await expect(page.getByRole('heading', { name: 'Server not reachable' })).toBeVisible()
  })

  test('while the update display says "Klarix is restarting" the notice does not cover the page', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    const probes: string[] = []
    // the health probe is what the notice would be built on; none may be made
    page.on('requestfailed', (request) => {
      if (new URL(request.url()).pathname === '/api/health') probes.push(request.url())
    })
    await cutOff(page, 'restarting')
    // the request failed: the window shows its own error, in the frame that stays
    await expect(page.getByRole('dialog').locator('.cl-notice--error')).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Server not reachable' })).toHaveCount(0)
    await expect(page.locator('.cl-update-slot, [data-hint="info"]').first()).toBeVisible()
    await expect(page.locator('[data-hint="info"]')).toHaveAttribute('data-state', 'restarting')
    expect(probes, 'no health probe while the update restarts the app').toEqual([])
  })
})

test.describe('crash page (release build)', () => {
  test.use({ allowPageErrors: true })

  // @headless: the copy button writes the real clipboard, which a visible run never touches (see playwright.config.ts)
  test('a render error shows the calm English page, copies the complete report and recovers on reload', { tag: '@headless' }, async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    // the answer of the server has the wrong shape: the page cannot be drawn. The list request carries the selected account (?accountId=), so the
    // matcher takes the path with or without a query.
    const goalsList = /\/api\/goals(\?.*)?$/
    await page.route(goalsList, (route) =>
      route.request().method() === 'GET' ? route.fulfill({ status: 200, contentType: 'application/json', body: '{"unexpected":true}' }) : route.continue())
    await page.goto('/goals')

    await expect(page.getByRole('heading', { name: 'Something went wrong' })).toBeVisible()
    await expect(page.getByText('Klarix could not display this page.')).toBeVisible()
    // release build: the calm page, not the developer console
    await expect(page.locator('.cl-devconsole, [class*="devconsole"]')).toHaveCount(0)
    await expect(page.getByText('TypeError')).toBeVisible()

    await page.getByRole('button', { name: 'Show details' }).click()
    await expect(page.getByText('Thrown by')).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Stack', exact: true })).toBeVisible()

    await page.getByRole('button', { name: /^Copy/ }).click()
    // the button says so once the text is on the clipboard; pasting before that finds the text of an earlier test
    await expect(page.getByRole('button', { name: /^Copied/ })).toBeVisible()
    const report = await pasteFromClipboard(page)
    expect(report).toContain('TypeError')
    expect(report).toContain('/goals')
    expect(report).toContain('release')

    await page.unroute(goalsList)
    await page.getByRole('button', { name: 'Reload page' }).click()
    await expect(page.getByRole('button', { name: 'Erstes Ziel anlegen' })).toBeVisible()
  })
})
