// Live helper: the intro opens once by itself, every screen shows its hints once, "?" brings them back,
// a control that is not on the page is skipped, and the tour stays out of the way of dialogs.
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { expect, test } from '../support/test.ts'

test.describe('live helper', () => {
  // The rest of the suite marks everything as seen; here the helper starts from nothing, like on a first visit
  test.use({ helperSeen: false })

  const intro = (page: import('@playwright/test').Page) => page.getByRole('dialog', { name: 'Willkommen bei Klarix' })
  const hint = (page: import('@playwright/test').Page) => page.locator('[data-helper="true"]').getByText(/Schritt \d+ von \d+/)
  const seen = (page: import('@playwright/test').Page) => page.evaluate(() => JSON.parse(localStorage.getItem('klarix_helper_seen') ?? 'null'))

  test('the intro opens once by itself; skipping marks it (and the screen) as seen; F5 does not bring it back', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.reload()
    await expect(intro(page)).toBeVisible()
    await expect(page.getByText('Schritt 1 von 6')).toBeVisible()

    // it is a real dialog: focus stays inside, Next moves on, Back goes back
    await page.getByRole('button', { name: 'Weiter' }).click()
    await expect(page.getByText('Schritt 2 von 6')).toBeVisible()
    await page.getByRole('button', { name: 'Zurück' }).click()
    await expect(page.getByText('Schritt 1 von 6')).toBeVisible()

    await page.keyboard.press('Escape')
    await expect(intro(page)).toBeHidden()
    const state = await seen(page)
    expect(state.intro).toBe(true)
    expect(state.screens).toContain('dashboard')

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    // nothing opens by itself any more (the intro delay is under a second; wait for the layout first)
    await expect(page.locator('[data-helper="true"]')).toHaveCount(0)
  })

  test('each screen shows its hints once on the first visit, the "?" button brings them back, the last step closes them', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    // intro already seen: only the screen hints are left
    await page.evaluate(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: [] })))
    await page.goto('/accounts')

    // the hints of the accounts screen start by themselves: a spotlight card with a step counter
    await expect(hint(page)).toBeVisible()
    await expect(page.getByText(/Schritt 1 von \d+/)).toBeVisible()
    await page.getByRole('button', { name: 'Überspringen', exact: true }).click()
    await expect(hint(page)).toBeHidden()
    expect((await seen(page)).screens).toContain('accounts')

    // never again on its own
    await page.reload()
    await expect(page.getByText('Übersicht aller angelegten Konten')).toBeVisible()
    await expect(page.locator('[data-helper="true"]')).toHaveCount(0)

    // but on request through the question mark
    await page.getByRole('button', { name: 'Live-Hilfe: Hinweise zu dieser Seite' }).click()
    await expect(page.getByText(/Schritt 1 von \d+/)).toBeVisible()
    const total = Number((await page.getByText(/Schritt 1 von \d+/).textContent())!.match(/von (\d+)/)![1])
    for (let i = 1; i < total; i += 1) await page.getByRole('button', { name: 'Weiter' }).click()
    await expect(page.getByText(`Schritt ${total} von ${total}`)).toBeVisible()
    await page.getByRole('button', { name: 'Fertig' }).click()
    await expect(page.locator('[data-helper="true"]')).toHaveCount(0)
  })

  test('a control that is not on the page is skipped instead of being pointed at (fewer steps without bookings than with)', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    await page.evaluate(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: ['dashboard', 'transactions'] })))
    const stepsOnTransactions = async () => {
      await page.goto('/transactions')
      await expect(page.getByText('Alle Einnahmen und Ausgaben aus deinen Bankverbindungen')).toBeVisible()
      await page.getByRole('button', { name: 'Live-Hilfe: Hinweise zu dieser Seite' }).click()
      const counter = page.getByText(/Schritt 1 von \d+/)
      await expect(counter).toBeVisible()
      const total = Number((await counter.textContent())!.match(/von (\d+)/)![1])
      await page.keyboard.press('Escape')
      await expect(page.locator('[data-helper="true"]')).toHaveCount(0)
      return total
    }

    const empty = await stepsOnTransactions()
    await seedTransactions(user.userId, account.id, [{ description: 'Hinweis E2E', amount: 5, type: 'Expense' }])
    const withBooking = await stepsOnTransactions()
    // the controls of a booking row only exist once there is a booking: their steps are left out, never pointed at nothing
    expect(empty).toBeLessThan(withBooking)
    expect(empty).toBeGreaterThan(0)
  })

  test('the helper waits while a dialog owns the screen and comes after it', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.evaluate(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: [] })))
    // a dialog is open from the start (in the URL): the screen's hints do not cover it
    await page.goto('/goals?dialog=new')
    await expect(page.getByRole('dialog', { name: 'Neues Sparziel' })).toBeVisible()
    await expect(page.locator('[data-helper="true"]')).toHaveCount(0)
    await page.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(page.getByText(/Schritt 1 von \d+/)).toBeVisible()
  })

  test('the hints of the settings only point at controls of the tab on display: the tab bar, the controls of that tab, the question mark', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/' })
    for (const [tab, steps] of [['profile', 3], ['appearance', 3], ['security', 5], ['help', 3]] as const) {
      await page.evaluate(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: [] })))
      await page.goto(`/profile?tab=${tab}`)
      await expect(page.locator('[data-helper="true"]').getByText(`Schritt 1 von ${steps}`), `tab ${tab}`).toBeVisible()
      await page.getByRole('button', { name: 'Überspringen', exact: true }).click()
    }
  })

  test('"Neu starten" under Help and info in the settings forgets everything and shows the intro again', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/' })
    await page.evaluate(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: ['account'] })))
    await page.goto('/profile?tab=help')
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    await expect(page.locator('[data-helper="true"]')).toHaveCount(0)
    await page.getByRole('button', { name: 'Neu starten' }).click()
    await expect(intro(page)).toBeVisible()
    expect((await seen(page)).intro).toBe(false)
  })
})

test.describe('live helper timing', () => {
  test.use({ helperSeen: false })

  test('the hints of a first-visited page appear within about a second, also on an empty list page', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/' })
    await page.evaluate(() => localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens: [] })))
    const t0 = Date.now()
    await page.goto('/debts')
    // no debts: only the "add" control exists, the other steps are skipped; the card must not wait for them
    await expect(page.locator('[data-helper="true"]').getByText(/Schritt 1 von \d+/)).toBeVisible({ timeout: 1500 })
    expect(Date.now() - t0).toBeLessThan(2500)
  })
})
