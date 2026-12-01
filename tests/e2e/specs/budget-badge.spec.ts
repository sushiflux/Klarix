// The "Budget-Planer" entry of the sidebar shows how many budgets of this month are over their plan (for the selected account, "Alle Konten" = all):
// a small count in the full sidebar, a dot on the icon in the slim rail, nothing at 0. It follows the account choice, navigation and every save or
// delete of a budget, and the label and the row never move when it appears or goes. Contrast is measured in all four looks.
import type { Locator, Page } from '@playwright/test'
import { createAccount, type ApiClient } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { measureElements, measureTokenPairs } from '../support/contrast.ts'
import { expect, test } from '../support/test.ts'

const GIRO = 'Girokonto Badge E2E'
const SPAR = 'Sparkonto Badge E2E'

const bar = (page: Page) => page.getByRole('radiogroup', { name: 'Konto auswählen' })
const sidebar = (page: Page) => page.getByRole('complementary', { name: 'Seitenleiste' })
/** The budget entry of the sidebar; its accessible name carries the count while there is one. */
const budgetLink = (page: Page, name: string | RegExp = /^Budget-Planer/) => sidebar(page).getByRole('link', { name })
const OVER_ONE = /^Budget-Planer\s*:\s*1 Budget in diesem Monat überschritten$/
const OVER_TWO = /^Budget-Planer\s*:\s*2 Budgets in diesem Monat überschritten$/
const OVER_THREE = /^Budget-Planer\s*:\s*3 Budgets in diesem Monat überschritten$/

interface Category { id: number; name: string; parentCategoryId: number | null }

/** Year, month and the 15th of the current month in the time zone of the browser (Europe/Berlin): bookings on that day count for this month at any time. */
function thisMonth() {
  const parts = Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin', year: 'numeric', month: '2-digit' }).formatToParts(new Date()).map((p) => [p.type, p.value]))
  const year = Number(parts.year)
  const month = Number(parts.month)
  return { year, month, day15: `${parts.year}-${parts.month}-15` }
}

async function mainCategories(api: ApiClient, count: number): Promise<Category[]> {
  const all = await api.ok<Category[]>('GET', '/categories')
  const main = all.filter((c) => c.parentCategoryId == null).sort((a, b) => a.name.localeCompare(b.name))
  expect(main.length, 'the default main categories').toBeGreaterThanOrEqual(count)
  return main.slice(0, count)
}

async function plan(api: ApiClient, categoryId: number, plannedAmount: number) {
  const { year, month } = thisMonth()
  await api.ok('PUT', '/budgets', { categoryId, plannedAmount, month, year })
}

/**
 * Two accounts, three budgets (50 / 100 / 20) and bookings of this month so that the count is 1 under the first account, 0 under the second
 * and 2 under "Alle Konten": first account c1 80 (over 50), c2 30; second account c1 10, c2 90, c3 15; together c1 90, c2 120 (over 100), c3 15.
 */
async function seedOverBudgets(userId: number, api: ApiClient) {
  const giro = await createAccount(api, GIRO)
  const spar = await api.ok<{ id: number }>('POST', '/accounts', { name: SPAR, type: 'Tagesgeld', color: '#2b8a3e', isDefault: false, currentBalance: 300 })
  const [c1, c2, c3] = await mainCategories(api, 3)
  await plan(api, c1.id, 50)
  await plan(api, c2.id, 100)
  await plan(api, c3.id, 20)
  const { day15 } = thisMonth()
  await seedTransactions(userId, giro.id, [
    { description: 'Badge Giro eins', amount: 80, type: 'Expense', date: day15, categoryId: c1.id },
    { description: 'Badge Giro zwei', amount: 30, type: 'Expense', date: day15, categoryId: c2.id },
  ])
  await seedTransactions(userId, spar.id, [
    { description: 'Badge Spar eins', amount: 10, type: 'Expense', date: day15, categoryId: c1.id },
    { description: 'Badge Spar zwei', amount: 90, type: 'Expense', date: day15, categoryId: c2.id },
    { description: 'Badge Spar drei', amount: 15, type: 'Expense', date: day15, categoryId: c3.id },
  ])
  return { giro, spar, c1, c2, c3 }
}

/** Boxes of the navigation rows: the row, its icon and the text of its label (the text, not the stretched label box). */
async function rows(page: Page, scope: Locator) {
  return scope.evaluate((root) => {
    const out: Record<string, { row: number[]; icon: number[]; text: number[] }> = {}
    const box = (r: DOMRect) => [Math.round(r.x * 100) / 100, Math.round(r.y * 100) / 100, Math.round(r.width * 100) / 100, Math.round(r.height * 100) / 100]
    for (const item of Array.from(root.querySelectorAll<HTMLElement>('.cl-nav-item'))) {
      const label = item.querySelector<HTMLElement>('.cl-nav-label')
      const icon = item.querySelector<HTMLElement>('.cl-nav-icon')
      if (!label || !icon) continue
      const range = document.createRange()
      range.selectNodeContents(label)
      const key = (label.textContent ?? '').trim() || (item.getAttribute('aria-label') ?? '')
      out[key] = { row: box(item.getBoundingClientRect()), icon: box(icon.getBoundingClientRect()), text: label.getBoundingClientRect().width > 0 ? box(range.getBoundingClientRect()) : [0, 0, 0, 0] }
    }
    return out
  })
}

type Rows = Awaited<ReturnType<typeof rows>>

/** Every row, icon and label text is where it was (half a pixel for sub-pixel rounding). */
function expectRowsUnchanged(before: Rows, after: Rows, what: string) {
  expect(Object.keys(after), `${what}: same rows`).toEqual(Object.keys(before))
  const moved: string[] = []
  for (const [key, a] of Object.entries(before)) {
    for (const part of ['row', 'icon', 'text'] as const) {
      const b = after[key][part]
      if (a[part].some((v, i) => Math.abs(v - b[i]) > 0.5)) moved.push(`${key}/${part}: ${JSON.stringify(a[part])} -> ${JSON.stringify(b)}`)
    }
  }
  expect(moved, `${what}: rows, icons or label texts moved or changed size`).toEqual([])
}

test.describe('budget count in the sidebar', () => {
  test('the count follows the account choice and the navigation, is spoken as text, and is gone at 0', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const { giro, c3 } = await seedOverBudgets(user.userId, api)

    // first account: one budget over its plan
    await page.goto('/transactions')
    await expect(bar(page).getByRole('radio', { name: GIRO })).toBeChecked()
    await expect(budgetLink(page, OVER_ONE)).toBeVisible()
    await expect(budgetLink(page, OVER_ONE).locator('.cl-nav-badge')).toHaveText('1')
    // the visible count is decoration, the sentence is the accessible name; no dot in the full sidebar
    await expect(budgetLink(page, OVER_ONE).locator('.cl-nav-badge')).toHaveAttribute('aria-hidden', 'true')
    await expect(sidebar(page).locator('.cl-nav-dot')).toHaveCount(0)
    // only the budget entry has one
    await expect(sidebar(page).locator('.cl-nav-badge')).toHaveCount(1)

    // second account: nothing over, nothing shown, the entry is a plain row again
    await bar(page).getByRole('radio', { name: SPAR }).click()
    await expect(budgetLink(page, 'Budget-Planer')).toBeVisible()
    await expect(sidebar(page).locator('.cl-nav-badge')).toHaveCount(0)
    await expect(sidebar(page).locator('.cl-nav-dot')).toHaveCount(0)

    // all accounts: the two budgets over their plan together ("Budgets" in the plural)
    await bar(page).getByRole('radio', { name: 'Alle Konten' }).click()
    await expect(budgetLink(page, OVER_TWO)).toBeVisible()
    await expect(budgetLink(page, OVER_TWO).locator('.cl-nav-badge')).toHaveText('2')

    // navigation reloads the number: a booking of another page's work arrives (here: straight into the database), the next click shows it
    await seedTransactions(user.userId, giro.id, [{ description: 'Badge Giro drei', amount: 30, type: 'Expense', date: thisMonth().day15, categoryId: c3.id }])
    await page.getByRole('link', { name: 'Dashboard', exact: true }).click()
    await expect(budgetLink(page, OVER_THREE)).toBeVisible()
    await expect(budgetLink(page, OVER_THREE).locator('.cl-nav-badge')).toHaveText('3')

    // F5 keeps it, and the badge is not a second link: the entry still leads to the planner
    await page.reload()
    await expect(budgetLink(page, OVER_THREE)).toBeVisible()
    await budgetLink(page, OVER_THREE).click()
    await expect(page).toHaveURL(/\/budget/)
    await expect(budgetLink(page, OVER_THREE)).toHaveAttribute('aria-current', 'page')
  })

  test('saving, changing and deleting a budget on the budget page updates the count at once', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const giro = await createAccount(api, GIRO)
    const food = (await api.ok<Category[]>('GET', '/categories')).find((c) => c.name === 'Lebensmittel' && c.parentCategoryId == null)!
    await seedTransactions(user.userId, giro.id, [{ description: 'Badge Einkauf', amount: 80, type: 'Expense', date: thisMonth().day15, categoryId: food.id }])

    // spending without a plan is not "over"
    await page.goto('/budget')
    await expect(page.getByRole('heading', { name: 'Budget-Planer', level: 1 })).toBeVisible()
    await expect(sidebar(page).locator('.cl-nav-badge')).toHaveCount(0)

    // a plan below the spending: over
    await page.getByRole('button', { name: 'Budget hinzufügen' }).first().click()
    const dialog = page.getByRole('dialog', { name: 'Neues Budget' })
    await dialog.getByRole('radio', { name: /Lebensmittel/ }).click()
    await dialog.getByLabel(/Monatliches Budget/).fill('50')
    await dialog.getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByRole('button', { name: 'Budget „Lebensmittel“ bearbeiten' })).toBeVisible()
    await expect(budgetLink(page, OVER_ONE)).toBeVisible()

    // raised above the spending: within the plan, the count goes (equal to the spending would still be within the plan)
    await page.getByRole('button', { name: 'Budget „Lebensmittel“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Budget bearbeiten' })
    await edit.getByLabel(/Monatliches Budget/).fill('80')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(edit).toBeHidden()
    await expect(budgetLink(page, 'Budget-Planer')).toBeVisible()
    await expect(sidebar(page).locator('.cl-nav-badge')).toHaveCount(0)

    // lowered again: over
    await page.getByRole('button', { name: 'Budget „Lebensmittel“ bearbeiten' }).click()
    await page.getByRole('dialog', { name: 'Budget bearbeiten' }).getByLabel(/Monatliches Budget/).fill('79,99')
    await page.getByRole('dialog', { name: 'Budget bearbeiten' }).getByRole('button', { name: 'Speichern' }).click()
    await expect(budgetLink(page, OVER_ONE)).toBeVisible()

    // deleted: nothing left to be over
    await page.getByRole('button', { name: 'Budget „Lebensmittel“ löschen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByText(/ist noch kein Budget festgelegt/)).toBeVisible()
    await expect(budgetLink(page, 'Budget-Planer')).toBeVisible()
    await expect(sidebar(page).locator('.cl-nav-badge')).toHaveCount(0)
  })

  test('the slim rail shows a dot on the icon instead of the count, and the accessible name and the tooltip carry the sentence', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    await seedOverBudgets(user.userId, api)
    await page.goto('/transactions')
    await sidebar(page).getByRole('button', { name: 'Seitenleiste einklappen' }).click()
    await expect(sidebar(page)).toHaveClass(/cl-sidebar--rail/)

    const link = sidebar(page).getByRole('link', { name: /^Budget-Planer\s*:\s*1 Budget in diesem Monat überschritten$/ })
    await expect(link).toBeVisible()
    await expect(link.locator('.cl-nav-dot')).toBeVisible()
    await expect(link.locator('.cl-nav-dot')).toHaveAttribute('aria-hidden', 'true')
    await expect(sidebar(page).locator('.cl-nav-badge')).toHaveCount(0)
    await link.hover()
    await expect(page.locator('.cl-tip', { hasText: '1 Budget in diesem Monat überschritten' })).toBeVisible()

    // the dot sits on the icon (inside the icon's neighbourhood), not somewhere else in the row
    const near = await link.evaluate((el) => {
      const icon = el.querySelector('.cl-nav-icon')!.getBoundingClientRect()
      const dot = el.querySelector('.cl-nav-dot')!.getBoundingClientRect()
      return { dx: dot.x + dot.width / 2 - (icon.x + icon.width), dy: dot.y + dot.height / 2 - icon.y }
    })
    expect(Math.abs(near.dx), 'dot at the icon corner (x)').toBeLessThanOrEqual(8)
    expect(Math.abs(near.dy), 'dot at the icon corner (y)').toBeLessThanOrEqual(8)

    // under the second account the dot is gone, the rail entry has its plain name
    await sidebar(page).getByRole('button', { name: 'Seitenleiste ausklappen' }).click()
    await bar(page).getByRole('radio', { name: SPAR }).click()
    await sidebar(page).getByRole('button', { name: 'Seitenleiste einklappen' }).click()
    await expect(sidebar(page).getByRole('link', { name: 'Budget-Planer', exact: true })).toBeVisible()
    await expect(sidebar(page).locator('.cl-nav-dot')).toHaveCount(0)
  })
})

// "Nothing moves": the count (or the dot) appears and goes; every row, icon and label text of the sidebar stays exactly where it was.
for (const language of ['de', 'en'] as const) {
  const sentence = language === 'de' ? /1 Budget in diesem Monat überschritten/ : /1 budget over limit this month/
  const planner = language === 'de' ? 'Budget-Planer' : 'Budget planner'
  const accountBar = language === 'de' ? 'Konto auswählen' : 'Choose account'
  const collapse = language === 'de' ? 'Seitenleiste einklappen' : 'Collapse sidebar'
  const expand = language === 'de' ? 'Seitenleiste ausklappen' : 'Expand sidebar'

  test.describe(`sidebar count, ${language}`, () => {
    test.use({ locale: language === 'de' ? 'de-DE' : 'en-GB' })

    test(`full sidebar at 1280 px: the count appears and goes without moving a row, an icon or a label`, async ({ page, asNewUser, api }) => {
      const { user } = await asNewUser({ path: '/' })
      await seedOverBudgets(user.userId, api)
      await page.goto('/transactions')
      const radios = page.getByRole('radiogroup', { name: accountBar })
      await radios.getByRole('radio', { name: SPAR }).click()
      const side = page.getByRole('complementary', { name: language === 'de' ? 'Seitenleiste' : 'Sidebar' })
      await expect(side.getByRole('link', { name: planner, exact: true })).toBeVisible()
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const without = await rows(page, side)

      await radios.getByRole('radio', { name: GIRO }).click()
      await expect(side.getByRole('link', { name: sentence })).toBeVisible()
      await expect(side.locator('.cl-nav-badge')).toHaveText('1')
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      expectRowsUnchanged(without, await rows(page, side), 'the count appears')

      await radios.getByRole('radio', { name: SPAR }).click()
      await expect(side.locator('.cl-nav-badge')).toHaveCount(0)
      expectRowsUnchanged(without, await rows(page, side), 'the count goes')
    })

    test(`rail: the dot appears and goes without moving a row, an icon or a label`, async ({ page, asNewUser, api }) => {
      const { user } = await asNewUser({ path: '/' })
      await seedOverBudgets(user.userId, api)
      await page.goto('/transactions')
      const side = page.getByRole('complementary', { name: language === 'de' ? 'Seitenleiste' : 'Sidebar' })
      const radios = page.getByRole('radiogroup', { name: accountBar })
      await radios.getByRole('radio', { name: SPAR }).click()
      await side.getByRole('button', { name: collapse }).click()
      await expect(side).toHaveClass(/cl-sidebar--rail/)
      await expect(side.getByRole('link', { name: planner, exact: true })).toBeVisible()
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const without = await rows(page, side)

      await side.getByRole('button', { name: expand }).click()
      await radios.getByRole('radio', { name: GIRO }).click()
      await side.getByRole('button', { name: collapse }).click()
      await expect(side.locator('.cl-nav-dot')).toBeVisible()
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      // a rail has no label text: the row and the icon are what must stay
      const withDot = await rows(page, side)
      expect(Object.keys(withDot).length).toBeGreaterThan(0)
      expectRowsUnchanged(without, withDot, 'the dot appears')
    })

    test(`phone drawer at 360 px: the count shows next to the label without a second line or a horizontal scroll`, async ({ page, asNewUser, api }) => {
      await page.setViewportSize({ width: 360, height: 740 })
      const { user } = await asNewUser({ path: '/' })
      await seedOverBudgets(user.userId, api)
      await page.goto('/transactions')
      const radios = page.getByRole('radiogroup', { name: accountBar })
      const menu = page.getByRole('button', { name: language === 'de' ? 'Menü öffnen' : 'Open menu' })
      const side = page.getByRole('complementary', { name: language === 'de' ? 'Seitenleiste' : 'Sidebar' })

      await radios.getByRole('radio', { name: SPAR }).click()
      await menu.click()
      await expect(side.getByRole('link', { name: planner, exact: true })).toBeVisible()
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const without = await rows(page, side)
      await page.keyboard.press('Escape')

      await radios.getByRole('radio', { name: GIRO }).click()
      await menu.click()
      await expect(side.getByRole('link', { name: sentence })).toBeVisible()
      await expect(side.locator('.cl-nav-badge')).toBeVisible()
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      expectRowsUnchanged(without, await rows(page, side), 'the count appears in the drawer')
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
      expect(overflow, 'the page is not wider than the window').toBeLessThanOrEqual(0)
    })
  })
}

// Contrast of the count (text on its fill) and of the rail dot against the sidebar, in the four looks: light and dark, each in "Klassisch" and "Leicht".
for (const theme of ['light', 'dark'] as const) {
  for (const design of ['klassisch', 'leicht'] as const) {
    test(`contrast of the count and the dot, ${theme} / ${design}`, async ({ page, asNewUser, api }) => {
      await page.addInitScript(([t, d]) => {
        try {
          localStorage.setItem('klarix_theme', t)
          localStorage.setItem('klarix_design', d)
        } catch {
          /* documents without storage */
        }
      }, [theme, design] as const)
      const { user } = await asNewUser({ path: '/' })
      await seedOverBudgets(user.userId, api)
      await page.goto('/transactions')
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
      await expect(page.locator('html')).toHaveAttribute('data-design', design)
      await expect(sidebar(page).locator('.cl-nav-badge')).toHaveText('1')
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))

      // the count: its text colour against its own fill (4.5:1), its fill against the sidebar (3:1)
      const text = await measureElements(page, [{ name: 'count text on its fill', selector: '.cl-nav-badge', min: 4.5, kind: 'text' }])
      const tokens = await measureTokenPairs(page, [
        { name: 'count / dot fill vs sidebar (UI)', fg: '--c-danger', bg: '--c-sidebar-bg', min: 3 },
        { name: 'count text token on fill token', fg: '--c-on-accent', bg: '--c-danger', min: 4.5 },
      ])
      const failures = [...text, ...tokens].filter((r) => r.ratio < r.min).map((r) => `${r.name}: ${r.ratio}:1 < ${r.min}:1 (${r.detail})`)
      expect(failures, `contrast of the budget count in ${theme} / ${design}`).toEqual([])

      // the rail dot: the real fill of the element against the real sidebar background
      await sidebar(page).getByRole('button', { name: 'Seitenleiste einklappen' }).click()
      const dot = sidebar(page).locator('.cl-nav-dot')
      await expect(dot).toBeVisible()
      const ratio = await dot.evaluate((el) => {
        const parse = (css: string) => (css.match(/[\d.]+/g) ?? []).slice(0, 3).map(Number)
        const lum = ([r, g, b]: number[]) => [r, g, b].map((v) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4 }).reduce((sum, v, i) => sum + v * [0.2126, 0.7152, 0.0722][i], 0)
        const side = el.closest('.cl-sidebar')!
        const [hi, lo] = [lum(parse(getComputedStyle(el).backgroundColor)), lum(parse(getComputedStyle(side).backgroundColor))].sort((a, b) => b - a)
        return (hi + 0.05) / (lo + 0.05)
      })
      expect(ratio, `rail dot against the sidebar in ${theme} / ${design}`).toBeGreaterThanOrEqual(3)
    })
  }
}
