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

test.describe('crash page (release build)', () => {
  test.use({ allowPageErrors: true })

  test('a render error shows the calm English page, copies the complete report and recovers on reload', async ({ page, asNewUser, api }) => {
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
    const report = await pasteFromClipboard(page)
    expect(report).toContain('TypeError')
    expect(report).toContain('/goals')
    expect(report).toContain('release')

    await page.unroute(goalsList)
    await page.getByRole('button', { name: 'Reload page' }).click()
    await expect(page.getByRole('button', { name: 'Erstes Ziel anlegen' })).toBeVisible()
  })
})
