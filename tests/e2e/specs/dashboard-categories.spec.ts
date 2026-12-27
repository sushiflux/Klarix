// Dashboard card "Ausgaben nach Kategorie": every booking counts under its most specific category (three on "Supermarkt" and four on its
// sub-category "Rewe" are two entries), the card shows all of them, and a long list scrolls inside the card instead of stretching the page.
import type { Page } from '@playwright/test'
import { createAccount, type ApiClient } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { fontsLoaded } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'

interface Category { id: number; name: string; parentCategoryId: number | null }

const card = (page: Page) => page.getByRole('region', { name: 'Ausgaben nach Kategorie' })
const variant = (page: Page, name: string) => card(page).getByRole('radio', { name, exact: true })

const createCategory = (api: ApiClient, name: string, parentCategoryId: number | null = null, color = '#0ea5e9') =>
  api.ok<Category>('POST', '/categories', { name, color, icon: 'shopping_cart', parentCategoryId })

/** Visible text of every row, with ordinary spaces. */
const rows = async (page: Page) => (await card(page).locator('.cl-catbar-row, .cl-legend-table-row').allInnerTexts()).map((t) => t.replace(/\s+/g, ' ').trim())

test.describe('expenses by category', () => {
  test.use({ viewport: { width: 1440, height: 900 } })

  test('bookings on a sub-category count there, bookings on the main category stay with it, in all three charts', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    // An own main category: the built-in ones take no sub-categories of a user
    const food = await createCategory(api, 'Supermarkt')
    const rewe = await createCategory(api, 'Rewe', food.id)
    await seedTransactions(user.userId, account.id, [
      ...[10.1, 20.2, 0.03].map((amount, i) => ({ description: `Markt ${i}`, amount, type: 'Expense' as const, categoryId: food.id })),
      ...[25, 25.5, 30.25, 9.99].map((amount, i) => ({ description: `Rewe ${i}`, amount, type: 'Expense' as const, categoryId: rewe.id })),
    ])
    await page.goto('/')

    await variant(page, 'Balken').click()
    await expect(card(page).locator('.cl-catbar-row')).toHaveCount(2)
    expect(await rows(page)).toEqual(['Rewe Supermarkt 90,74 € 75 %', 'Supermarkt 30,33 € 25 %'].map((t) => expect.stringMatching(new RegExp(t.replace(/ \d+ %$/, ' .*%')))))

    for (const name of ['Rose', 'Donut']) {
      await variant(page, name).click()
      await expect(card(page).locator('.cl-legend-table-row')).toHaveCount(2)
      const [first, second] = await rows(page)
      expect(first).toMatch(/^75 % Rewe Supermarkt 90,74 €$/)
      expect(second).toMatch(/^25 % Supermarkt 30,33 €$/)
      // The text alternative of the chart has the same two entries and names the main category
      const cells = await card(page).locator('.cl-sr-only tbody tr').allTextContents()
      expect(cells.map((c) => c.replace(/\s+/g, ' '))).toEqual([expect.stringContaining('Rewe (Supermarkt)90,74 €'), expect.stringContaining('Supermarkt30,33 €')])
    }
    // The rows are information: nothing in the list can be clicked
    await expect(card(page).locator('.cl-dash-cats-list').getByRole('button')).toHaveCount(0)
  })

  test('an old link to the former breakdown window opens the plain dashboard', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    for (const query of ['dialog=subcategories&cat=1', 'dialog=categories']) {
      await page.goto(`/?${query}`)
      await expect(card(page)).toBeVisible()
      await expect(page.getByRole('dialog')).toHaveCount(0)
      await expect(page.getByRole('alert')).toHaveCount(0)
    }
  })

  test('forty categories: all are listed, the list scrolls inside the card, the page does not grow', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    const few = await createCategory(api, 'Nummer 0')
    await seedTransactions(user.userId, account.id, [{ description: 'Eins', amount: 100, type: 'Expense', categoryId: few.id }])
    await page.goto('/')
    await variant(page, 'Balken').click()
    await expect(card(page).locator('.cl-catbar-row')).toHaveCount(1)
    const height = () => page.locator('.cl-main').evaluate((el) => el.scrollHeight)
    const before = await height()

    for (let i = 1; i < 40; i += 1) {
      const c = await createCategory(api, `Nummer ${i}`)
      await seedTransactions(user.userId, account.id, [{ description: `Buchung ${i}`, amount: 100 - i, type: 'Expense', categoryId: c.id }])
    }
    await page.reload()
    for (const [name, selector] of [['Balken', '.cl-catbar-row'], ['Donut', '.cl-legend-table-row']] as const) {
      await variant(page, name).click()
      await expect(card(page).locator(selector)).toHaveCount(40)
      const list = card(page).locator('.cl-dash-cats-list')
      expect(await list.evaluate((el) => el.scrollHeight > el.clientHeight + 1), `${name}: the list scrolls`).toBe(true)
      await card(page).locator(selector).last().scrollIntoViewIfNeeded()
      await expect(card(page).locator(selector).last()).toBeInViewport()
    }
    // five recent bookings instead of one may add their rows, the 40 categories may not
    expect(await height() - before).toBeLessThan(5 * 80)
  })

  test('the pointer hits the right slice at every text size', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    const big = await createCategory(api, 'Rechte Hälfte')
    const small = await createCategory(api, 'Linke Hälfte', null, '#ef4444')
    await seedTransactions(user.userId, account.id, [
      { description: 'a', amount: 51, type: 'Expense', categoryId: big.id },
      { description: 'b', amount: 49, type: 'Expense', categoryId: small.id },
    ])
    for (const size of ['normal', 'huge']) {
      await page.evaluate((s) => localStorage.setItem('klarix_text_size', s), size)
      await page.goto('/')
      await variant(page, 'Donut').click()
      const host = card(page).locator('.cl-chart-host')
      await host.scrollIntoViewIfNeeded()
      await fontsLoaded(page)
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const box = (await host.boundingBox())!
      // The ring is the largest circle that fits; its middle line lies at about 0.7 of the radius
      const reach = (Math.min(box.width, box.height) / 2) * 0.7
      const tip = host.locator('div', { hasText: '€' }).last()
      for (const [name, side] of [['Rechte Hälfte', 1], ['Linke Hälfte', -1]] as const) {
        await page.mouse.move(box.x + box.width / 2 + side * reach, box.y + box.height / 2, { steps: 4 })
        await expect(tip, `${size}: tooltip of the slice under the pointer`).toBeVisible()
        await expect(host, `${size}: ${name}`).toContainText(name)
      }
    }
  })
})

test.describe('arrangement', () => {
  for (const [width, height, columns] of [[390, 844, 1], [1280, 800, 2], [1920, 1080, 2], [1440, 2560, 1], [5120, 1440, 2]] as const) {
    test(`${width} x ${height}: ${columns === 2 ? 'the categories stand on the right over the full height' : 'trend, categories, recent transactions below each other'}`, async ({ page, asNewUser, api }) => {
      await page.setViewportSize({ width, height })
      const { user } = await asNewUser({ path: '/' })
      const account = await createAccount(api)
      await seedTransactions(user.userId, account.id, Array.from({ length: 6 }, (_, i) => ({ description: `Zeile ${i}`, amount: 5 + i, type: 'Expense' as const, daysAgo: i })))
      await page.goto('/')
      const recent = page.locator('.cl-dash-recent')
      await expect(recent.locator('li')).toHaveCount(5)
      await fontsLoaded(page)
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const box = async (selector: string) => (await page.locator(selector).boundingBox())!
      const [period, trend, cats, last] = [await box('[data-hint="dash-period"]'), await box('.cl-dash-trend'), await box('.cl-dash-cats'), await box('.cl-dash-recent')]
      expect(period.y + period.height).toBeLessThanOrEqual(trend.y)
      if (columns === 2) {
        expect(cats.x).toBeGreaterThan(trend.x + trend.width)
        expect(cats.width).toBeGreaterThan(trend.width)
        expect(Math.abs(cats.y - trend.y)).toBeLessThan(1)
        expect(Math.abs(cats.y + cats.height - (last.y + last.height))).toBeLessThan(1)
      } else {
        expect(cats.y).toBeGreaterThan(trend.y + trend.height)
        expect(last.y).toBeGreaterThan(cats.y + cats.height)
      }
      // On the large screens the chart gets clearly more room than the list below it
      if (width >= 1920) expect(trend.height).toBeGreaterThan(last.height * 1.4)
      // No recent transaction is cut off
      const cut = await recent.evaluate((el) => [...el.querySelectorAll('li')].filter((li) => li.getBoundingClientRect().bottom > el.getBoundingClientRect().bottom + 0.5).length)
      expect(cut).toBe(0)
      expect(await page.locator('.cl-main').evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(0)
    })
  }
})
