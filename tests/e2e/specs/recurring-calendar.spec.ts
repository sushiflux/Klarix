// Recurring transactions above the list: the calendar is folded at first, and a labelled button (or a click on the head of the card) opens it.
import type { Page } from '@playwright/test'
import { createAccount } from '../support/api.ts'
import { expect, test } from '../support/test.ts'

const panel = (page: Page) => page.locator('[data-hint="calendar"]')
const show = (page: Page) => panel(page).getByRole('button', { name: 'Kalender anzeigen' })
const hide = (page: Page) => panel(page).getByRole('button', { name: 'Kalender ausblenden' })
const calendar = (page: Page) => panel(page).getByRole('radio', { name: 'Kalender' })

test('folded at the first visit; opens and closes by the button, which keeps its size', async ({ page, asNewUser, api }) => {
  await asNewUser({ path: '/' })
  await createAccount(api)
  await page.goto('/transactions')
  await expect(show(page)).toBeVisible()
  await expect(show(page)).toHaveAttribute('aria-expanded', 'false')
  await expect(calendar(page)).toHaveCount(0)
  const before = (await show(page).boundingBox())!
  expect(before.height).toBeGreaterThanOrEqual(48)

  await show(page).click()
  await expect(calendar(page)).toBeVisible()
  await expect(hide(page)).toHaveAttribute('aria-expanded', 'true')
  expect(await hide(page).boundingBox()).toEqual(before)
  await hide(page).click()
  await expect(calendar(page)).toHaveCount(0)
})

test('the head of the card opens it too; month arrows and pin keep their own click', async ({ page, asNewUser, api }) => {
  await asNewUser({ path: '/' })
  await createAccount(api)
  await page.goto('/transactions')
  const month = panel(page).locator('.cl-cal-month-label')
  await expect(month).toBeVisible()
  const first = await month.textContent()

  await panel(page).getByRole('button', { name: 'Nächster Monat' }).click()
  await expect(month).not.toHaveText(first!)
  await expect(calendar(page)).toHaveCount(0)

  await month.click()
  await expect(calendar(page)).toBeVisible()
  await panel(page).getByRole('radio', { name: 'Liste' }).click()
  await expect(calendar(page)).toBeVisible()
  await month.click()
  await expect(calendar(page)).toHaveCount(0)

  // Pinned: open without a fold button, a click on the head changes nothing, and it stays that way after F5
  await panel(page).locator('button[aria-pressed]').click()
  await expect(calendar(page)).toBeVisible()
  await expect(show(page).or(hide(page))).toHaveCount(0)
  await month.click()
  await expect(calendar(page)).toBeVisible()
  await page.reload()
  await expect(calendar(page)).toBeVisible()
  await panel(page).locator('button[aria-pressed="true"]').click()
  await expect(show(page).or(hide(page))).toBeVisible()
})
