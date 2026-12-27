// The views of the two dashboard charts: income against expenses (bars, trend, difference, saved, share) and expenses by category
// (bars, columns, trend, rose, donut). Every view can be chosen and survives a reload, switching never changes the height of a card,
// and on a phone nothing is cut at any text size.
import type { Locator, Page } from '@playwright/test'
import { createAccount, type ApiClient } from '../support/api.ts'
import { seedTransactions, type SeedTransaction } from '../support/db.ts'
import { fontsLoaded } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'

const TEXTS = {
  de: {
    locale: 'de-DE', trend: 'Einnahmen vs. Ausgaben', cat: 'Ausgaben nach Kategorie', others: 'Weitere',
    trendViews: ['Balken', 'Verlauf', 'Differenz', 'Angespart', 'Anteil'], catViews: ['Balken', 'Säulen', 'Verlauf', 'Rose', 'Donut'],
  },
  en: {
    locale: 'en-GB', trend: 'Income vs. expenses', cat: 'Expenses by category', others: 'Others',
    trendViews: ['Bars', 'Trend', 'Difference', 'Saved', 'Share'], catViews: ['Bars', 'Columns', 'Trend', 'Rose', 'Donut'],
  },
} as const

const region = (page: Page, name: string) => page.getByRole('region', { name, exact: true })

/** A day in the month `back` months ago that is never in the future. */
function day(back: number): string {
  const now = new Date()
  const d = new Date(now.getFullYear(), now.getMonth() - back, 1)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-01`
}

const NAMES = ['Miete', 'Lebensmittelgeschäft', 'Stromversorger', 'Versicherungsbeiträge', 'Mobilität', 'Freizeit', 'Kleidung', 'Gesundheit', 'Bücher', 'Geschenke', 'Haustier']

/** Eleven categories over three months plus income; the middle month ends below zero. */
async function seed(api: ApiClient, userId: number) {
  const account = await createAccount(api)
  const rows: SeedTransaction[] = []
  for (const [i, name] of NAMES.entries()) {
    const c = await api.ok<{ id: number }>('POST', '/categories', { name: `E2E ${name}`, color: '#6366f1', icon: 'shopping_cart', parentCategoryId: null })
    for (const back of [0, 1, 2]) rows.push({ description: `${name} ${back}`, amount: 400 - i * 30 + back, type: 'Expense', categoryId: c.id, date: day(back) })
  }
  for (const [back, amount] of [[2, 3000], [1, 900], [0, 2800]]) rows.push({ description: `Gehalt ${back}`, amount, type: 'Income', date: day(back) })
  await seedTransactions(userId, account.id, rows)
  return account
}

/** The chosen view is drawn and at rest. */
async function settled(page: Page) {
  await expect(page.locator('.cl-dashboard .cl-spinner')).toHaveCount(0)
  await fontsLoaded(page)
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
}

async function choose(page: Page, card: Locator, view: string) {
  const radio = card.getByRole('radio', { name: view, exact: true })
  await radio.click()
  await expect(radio).toHaveAttribute('aria-checked', 'true')
  await settled(page)
}

const saved = (page: Page) => page.waitForResponse((r) => r.url().includes('/api/dashboard/settings') && r.request().method() === 'PUT')

const heights = (page: Page) =>
  page.locator('.cl-dash-trend, .cl-dash-cats, .cl-dash-recent').evaluateAll((els) => els.map((el) => Math.round(el.getBoundingClientRect().height)))

const pageOverflow = (page: Page) => page.locator('.cl-main').evaluate((el) => el.scrollWidth - el.clientWidth)

for (const [width, height] of [[1920, 1080], [1280, 800], [390, 844]] as const) {
  test(`${width} x ${height}: switching through all views keeps every card at its height and the page as wide as the window`, async ({ page, asNewUser, api }) => {
    await page.setViewportSize({ width, height })
    const { user } = await asNewUser({ path: '/' })
    await seed(api, user.userId)
    await page.goto('/?months=3')
    const t = TEXTS.de
    const trend = region(page, t.trend)
    const cats = region(page, t.cat)
    await choose(page, trend, t.trendViews[0])
    await choose(page, cats, t.catViews[0])
    const before = await heights(page)
    for (let i = 0; i < 5; i += 1) {
      await choose(page, trend, t.trendViews[i])
      await choose(page, cats, t.catViews[i])
      expect(await heights(page), `${t.trendViews[i]} / ${t.catViews[i]}`).toEqual(before)
      expect(await pageOverflow(page)).toBeLessThanOrEqual(0)
    }
  })
}

test.describe('on a wide screen', () => {
  test.use({ viewport: { width: 1920, height: 1080 } })

  test('each new view is drawn and is still chosen after a reload', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    await seed(api, user.userId)
    await page.goto('/?months=3')
    const trend = region(page, TEXTS.de.trend)
    const cats = region(page, TEXTS.de.cat)
    for (const [trendView, catView] of [['Differenz', 'Säulen'], ['Angespart', 'Verlauf']]) {
      let write = saved(page)
      await choose(page, trend, trendView)
      await write
      write = saved(page)
      await choose(page, cats, catView)
      await write
      await page.reload()
      await expect(trend.getByRole('radio', { name: trendView, exact: true })).toHaveAttribute('aria-checked', 'true')
      await expect(cats.getByRole('radio', { name: catView, exact: true })).toHaveAttribute('aria-checked', 'true')
      await settled(page)
      if (trendView === 'Differenz') {
        // The middle month ends below zero: the figure carries a real minus sign
        await expect(trend.locator('.cl-chart-host svg')).toContainText('−')
        await expect(trend.locator('.cl-chart-host svg')).toContainText('+')
        await expect(trend.locator('.cl-sr-only tbody tr')).toHaveCount(3)
        await expect(cats.locator('.cl-colchart-col')).toHaveCount(NAMES.length)
        // Every name is whole, and what does not fit scrolls inside the card
        const cut = await cats.locator('.cl-colchart-name').evaluateAll((els) => els.filter((el) => el.scrollWidth > el.clientWidth + 1 || el.scrollHeight > el.clientHeight + 1).length)
        expect(cut).toBe(0)
        const scroller = cats.locator('.cl-dash-cols-scroll')
        expect(await scroller.evaluate((el) => el.scrollWidth > el.clientWidth)).toBe(true)
        await cats.locator('.cl-colchart-col').last().scrollIntoViewIfNeeded()
        await expect(cats.locator('.cl-colchart-name').last()).toBeInViewport()
        expect(await pageOverflow(page)).toBeLessThanOrEqual(0)
      } else {
        await expect(trend.getByText('Nicht der Kontostand.')).toBeVisible()
        await expect(trend.locator('.cl-chart-host svg')).toContainText('Start')
        await expect(cats.locator('.cl-dash-line-toggle')).toHaveCount(9)
      }
    }
  })

  test('the legend switches single lines off and on, by mouse and keyboard', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    await seed(api, user.userId)
    await page.goto('/?months=3')
    const cats = region(page, TEXTS.de.cat)
    await choose(page, cats, 'Verlauf')
    const toggles = cats.locator('.cl-dash-line-toggle')
    await expect(toggles).toHaveCount(9)
    await expect(toggles.last()).toHaveText('Weitere')
    // The pointer over the middle month: the tooltip lists the lines that are on, largest first
    const host = cats.locator('.cl-chart-host')
    const tooltip = async () => {
      await page.mouse.move(0, 0)
      const box = (await host.boundingBox())!
      await page.mouse.move(box.x + box.width / 2 + 20, box.y + box.height / 2, { steps: 4 })
      await expect(host).toContainText('Weitere')
      return (await host.locator(':scope > div').last().innerText()).replace(/\s+/g, ' ')
    }
    let text = await tooltip()
    expect(text.indexOf('E2E Miete')).toBeLessThan(text.indexOf('E2E Lebensmittelgeschäft'))

    const rent = cats.getByRole('button', { name: 'E2E Miete' })
    await rent.click()
    await expect(rent).toHaveAttribute('aria-pressed', 'false')
    text = await tooltip()
    expect(text).not.toContain('E2E Miete')

    await rent.focus()
    await page.keyboard.press('Space')
    await expect(rent).toHaveAttribute('aria-pressed', 'true')
    await page.keyboard.press('Enter')
    await expect(rent).toHaveAttribute('aria-pressed', 'false')

    for (const button of await toggles.all()) {
      if ((await button.getAttribute('aria-pressed')) === 'true') await button.click()
    }
    await expect(cats.getByText('Alle Linien sind ausgeblendet.')).toBeVisible()
  })

  test('a single period still shows something', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    await seed(api, user.userId)
    await page.goto('/?months=1')
    const trend = region(page, TEXTS.de.trend)
    const cats = region(page, TEXTS.de.cat)
    await choose(page, cats, 'Verlauf')
    await expect(cats.getByText('Nur ein Zeitabschnitt.')).toBeVisible()
    // one symbol per line
    await expect(cats.locator('.cl-dash-line-toggle')).toHaveCount(9)
    await expect(cats.locator('.cl-chart-host svg path[transform]').first()).toBeVisible()
    await choose(page, trend, 'Angespart')
    await expect(trend.locator('.cl-chart-host svg')).toContainText('Start')
    await expect(trend.locator('.cl-sr-only tbody tr')).toHaveCount(1)
    await choose(page, trend, 'Differenz')
    await expect(trend.locator('.cl-chart-host svg')).toContainText('+')
  })

  test('without any expenses every view says so or shows zero, and nothing breaks', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/?months=3')
    const trend = region(page, TEXTS.de.trend)
    const cats = region(page, TEXTS.de.cat)
    for (let i = 0; i < 5; i += 1) {
      await choose(page, trend, TEXTS.de.trendViews[i])
      await choose(page, cats, TEXTS.de.catViews[i])
      await expect(cats.getByText('Keine Ausgaben in diesem Zeitraum')).toBeVisible()
    }
    await expect(page.getByRole('alert')).toHaveCount(0)
  })

  test('an answer without the trend field does not break the page', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    await seed(api, user.userId)
    await page.route(/\/api\/dashboard(\?|$)/, async (route) => {
      const response = await route.fetch()
      const body = await response.json()
      delete body.categoryTrend
      await route.fulfill({ response, json: body })
    })
    await page.goto('/?months=3')
    const cats = region(page, TEXTS.de.cat)
    await choose(page, cats, 'Verlauf')
    await expect(cats.getByText('Für den Verlauf hat der Server keine Daten geliefert.')).toBeVisible()
    await choose(page, cats, 'Säulen')
    await expect(cats.locator('.cl-colchart-col')).toHaveCount(NAMES.length)
  })
})

for (const language of ['de', 'en'] as const) {
  const t = TEXTS[language]
  test.describe(`phone, ${language}`, () => {
    test.use({ locale: t.locale, viewport: { width: 390, height: 844 } })

    test('at every text size all ten options are whole and no view makes the page wider', async ({ page, asNewUser, api }) => {
      test.setTimeout(120_000)
      const { user } = await asNewUser({ path: '/' })
      await seed(api, user.userId)
      for (const size of ['normal', 'large', 'xlarge', 'huge']) {
        await page.evaluate((s) => localStorage.setItem('klarix_text_size', s), size)
        await page.goto('/?months=3')
        await settled(page)
        for (let i = 0; i < 5; i += 1) {
          for (const [name, views] of [[t.trend, t.trendViews], [t.cat, t.catViews]] as const) {
            const card = region(page, name)
            await choose(page, card, views[i])
            await expect(card.getByRole('radio')).toHaveCount(5)
            const problems = await card.evaluate((el) => {
              const box = el.getBoundingClientRect()
              return [...el.querySelectorAll<HTMLElement>('[role="radio"], .cl-dash-line-toggle')]
                .filter((b) => {
                  const r = b.getBoundingClientRect()
                  return r.left < box.left - 1 || r.right > box.right + 1 || b.scrollWidth > b.clientWidth + 1
                })
                .map((b) => b.textContent)
            })
            expect(problems, `${size}, ${views[i]}: cut options`).toEqual([])
            expect(await pageOverflow(page), `${size}, ${views[i]}: page width`).toBeLessThanOrEqual(0)
          }
        }
      }
    })
  })
}

test('at the largest text size on a phone the bar rows do not run into each other', async ({ page, asNewUser, api }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  const { user } = await asNewUser({ path: '/' })
  await seed(api, user.userId)
  await page.evaluate(() => localStorage.setItem('klarix_text_size', 'huge'))
  await page.goto('/?months=3')
  const cats = region(page, TEXTS.de.cat)
  await choose(page, cats, 'Balken')
  const crowded = await cats.locator('.cl-catbar-row').evaluateAll((rows) =>
    rows.filter((row) => {
      const box = row.getBoundingClientRect()
      return [...row.children].some((child) => child.getBoundingClientRect().bottom > box.bottom + 1)
    }).length)
  expect(crowded).toBe(0)
})
