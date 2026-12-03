// The balance tile of a bank-linked account shows running balances like the bank app (booked, incl. pending, incl. upcoming direct debits).
// Rigid layout: when those lines appear after a sync, nothing on the page moves or changes size. German (longer texts) and English, desktop and 360 px.
import { expect, type Page } from '@playwright/test'
import { fontsLoaded, snapshot, expectNothingMoved } from '../support/layout.ts'
import { NOW_SQL, sql } from '../support/db.ts'
import { test } from '../support/test.ts'

const TEXTS = {
  de: { locale: 'de-DE', booked: /gebucht: /, pending: /inkl\. vorgemerkt: /, upcoming: /inkl\. anstehende Lastschriften: /, balance: 'Kontostand' },
  en: { locale: 'en-GB', booked: /booked: /, pending: /incl\. pending: /, upcoming: /incl\. upcoming direct debits: /, balance: 'Balance' },
} as const

/** The dashboard is loaded and at rest: tiles and chart cards shown, icon font loaded, entrance animations finished. */
async function settled(page: Page, balance: string) {
  await expect(page.locator('.cl-statcard-label', { hasText: balance }).first()).toBeVisible()
  await expect(page.locator('.cl-dash-analytics')).toBeVisible()
  await expect(page.locator('.cl-dash-recent')).toBeVisible()
  await fontsLoaded(page)
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
}

/** Box of every statistic tile of the dashboard (the tiles are not part of the generic snapshot). */
async function tiles(page: Page) {
  return page.locator('.cl-statcard').evaluateAll((els) =>
    els.map((el) => {
      const r = el.getBoundingClientRect()
      return { label: el.querySelector('.cl-statcard-label')?.textContent?.trim() ?? '', x: Math.round(r.x * 100) / 100, y: Math.round(r.y * 100) / 100, w: Math.round(r.width * 100) / 100, h: Math.round(r.height * 100) / 100 }
    }),
  )
}

for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    const t = TEXTS[language]

    test.describe(`balance tile, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      test('the running balances appear after a sync and nothing on the page moves or changes size', async ({ page, asNewUser, api }) => {
        await asNewUser({ path: '/' })
        await api.ok('POST', '/bank-connections', {
          bankName: 'Kachel Bank E2E', blzCode: 12345678, finTsUrl: 'https://127.0.0.1:1/fints', username: 'u', pin: 'p', iban: 'DE89370400440532013000', accountName: 'Kachel E2E',
        })
        const accounts = await api.ok<{ account: { id: number }; isBankLinked: boolean }[]>('GET', '/accounts')
        expect(accounts).toHaveLength(1)
        expect(accounts[0].isBankLinked).toBe(true)
        const accountId = accounts[0].account.id
        // The state right after the first sync: a booked balance, nothing pending yet
        await sql(`update "BankConnectionAccounts" set "LastBankBalance"=?, "LastSync"=${NOW_SQL}, "LastPendingAmount"=null, "LastUpcomingAmount"=null where "AccountId"=?`, ['850.4', accountId])

        await page.goto(`/?account=${accountId}`)
        await settled(page, t.balance)
        await expect(page.getByText(t.booked)).toHaveCount(0)
        const before = await snapshot(page)
        const tilesBefore = await tiles(page)

        // The next sync brings pending items and an announced direct debit
        await sql(`update "BankConnectionAccounts" set "LastPendingAmount"=?, "LastUpcomingAmount"=? where "AccountId"=?`, ['-925.3', '-45.2', accountId])
        await page.reload()
        await expect(page.getByText(t.booked)).toBeVisible()
        await expect(page.getByText(t.pending)).toBeVisible()
        await expect(page.getByText(t.upcoming)).toBeVisible()
        await settled(page, t.balance)
        expectNothingMoved(before, await snapshot(page), 'running balances appear in the balance tile')
        expect(await tiles(page), 'the statistic tiles keep position and size').toEqual(tilesBefore)

        // The lines are complete and not clipped, whatever the width and language
        const clipped = await page.locator('.cl-bal-slot-text').evaluateAll((els) =>
          els.filter((el) => el.scrollHeight > el.clientHeight + 1 || el.scrollWidth > el.clientWidth + 1).map((el) => el.textContent),
        )
        expect(clipped, 'a running-balance line is cut off').toEqual([])

        // And they go away again (a later sync without pending items): still nothing moves
        await sql(`update "BankConnectionAccounts" set "LastPendingAmount"=null, "LastUpcomingAmount"=null where "AccountId"=?`, [accountId])
        await page.reload()
        await settled(page, t.balance)
        await expect(page.getByText(t.booked)).toHaveCount(0)
        expectNothingMoved(before, await snapshot(page), 'running balances disappear again')
        expect(await tiles(page)).toEqual(tilesBefore)
      })
    })
  }
}
