// Every main screen: one page heading, nothing wider than the window at the narrowest supported width (360 px) in German and English,
// no uncaught errors (the test base fails on those), no failed requests of the app itself.
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { expect, test } from '../support/test.ts'

const SCREENS = ['/', '/accounts', '/transactions', '/budget', '/goals', '/debts', '/categories', '/anomalies', '/profile', '/profile?tab=appearance', '/profile?tab=security', '/profile?tab=help'] as const

test.describe('main screens', () => {
  test('every screen has exactly one h1 with the page title', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    await seedTransactions(user.userId, account.id, [{ description: 'Titel E2E', amount: 1, type: 'Expense' }])
    const without: string[] = []
    for (const path of SCREENS) {
      await page.goto(path)
      await expect(page.locator('main .cl-page-title').first()).toBeVisible()
      const headings = await page.locator('main h1').count()
      if (headings !== 1) without.push(`${path}: ${headings} h1 elements`)
    }
    expect(without, 'screen readers navigate by the page heading: every screen needs exactly one h1').toEqual([])
  })

  test('the administration has its h1 too', async ({ page, asAdmin }) => {
    await asAdmin('/admin')
    await expect(page.locator('main h1')).toHaveCount(1)
  })

  for (const [locale, name] of [['de-DE', 'German'], ['en-GB', 'English']] as const) {
    test.describe(`${name} at 360 px`, () => {
      test.use({ locale, viewport: { width: 360, height: 740 } })

      test('no screen is wider than the window and the content is reachable through the menu button', async ({ page, asNewUser, api }) => {
        const { user } = await asNewUser({ path: '/' })
        const account = await createAccount(api)
        await seedTransactions(user.userId, account.id, [{ description: 'Sehr lange Beschreibung einer Buchung die nicht umbricht E2E', amount: 1234567.89, type: 'Expense' }])
        await api.ok('POST', '/goals', { name: 'Ein sehr langer Name eines Sparziels fuer den Test', targetAmount: 1000, currentAmount: 10, deadline: null, color: '#6366f1', icon: 'savings', notes: '' })

        const wide: string[] = []
        for (const path of SCREENS) {
          await page.goto(path)
          await expect(page.locator('main .cl-page-title').first()).toBeVisible()
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
          const widths = await page.evaluate(() => ({ doc: document.documentElement.scrollWidth, client: document.documentElement.clientWidth, main: (document.querySelector('main') as HTMLElement).scrollWidth, mainClient: (document.querySelector('main') as HTMLElement).clientWidth }))
          if (widths.doc > widths.client || widths.main > widths.mainClient) wide.push(`${path}: document ${widths.doc}/${widths.client}, main ${widths.main}/${widths.mainClient}`)
        }
        expect(wide, 'horizontal overflow at 360 px').toEqual([])

        // below 900 px the sidebar is a drawer behind the menu button
        await page.goto('/')
        const menu = page.getByRole('button', { name: /Menü öffnen|Open menu/ })
        await expect(menu).toBeVisible()
        await menu.click()
        await expect(page.getByRole('link', { name: /Konten|Accounts/ }).first()).toBeVisible()
        await page.keyboard.press('Escape')
      })
    })
  }
})
