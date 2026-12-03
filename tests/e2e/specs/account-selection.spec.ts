// The account choice is shared by Dashboard, Transactions and Budget: ?account=<id> or ?account=all in the address, the account created
// first as the default, "Alle Konten" always last, and the choice carries from page to page through the sidebar.
import type { Page } from '@playwright/test'
import { createAccount, type ApiClient } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { expect, test } from '../support/test.ts'

const bar = (page: Page) => page.getByRole('radiogroup', { name: 'Konto auswählen' })
const accountParam = (page: Page) => new URL(page.url()).searchParams.get('account')

async function twoAccounts(userId: number, api: ApiClient) {
  const giro = await createAccount(api, 'Giro Auswahl E2E')
  const spar = await api.ok<{ id: number }>('POST', '/accounts', { name: 'Spar Auswahl E2E', type: 'Tagesgeld', color: '#2b8a3e', isDefault: false, currentBalance: 300 })
  await seedTransactions(userId, giro.id, [{ description: 'Giro Buchung E2E', amount: 12, type: 'Expense' }])
  await seedTransactions(userId, spar.id, [{ description: 'Spar Buchung E2E', amount: 8, type: 'Expense' }])
  return { giro, spar }
}

test.describe('account selection', () => {
  test('the first account is the default, "Alle Konten" comes last, and the choice follows through the sidebar', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const { giro, spar } = await twoAccounts(user.userId, api)

    // Dashboard: accounts in creation order, "Alle Konten" last, the first account selected and written into the address
    await page.goto('/')
    await expect(bar(page).getByRole('radio')).toHaveText(['Giro Auswahl E2E', 'Spar Auswahl E2E', 'Alle Konten'])
    await expect(bar(page).getByRole('radio', { name: 'Giro Auswahl E2E' })).toBeChecked()
    await expect.poll(() => accountParam(page)).toBe(String(giro.id))

    // choose the second account, then open Transactions through the sidebar (a link without any parameter)
    await bar(page).getByRole('radio', { name: 'Spar Auswahl E2E' }).click()
    await expect.poll(() => accountParam(page)).toBe(String(spar.id))
    await page.getByRole('link', { name: 'Transaktionen', exact: true }).click()
    await expect(page).toHaveURL(/\/transactions/)
    await expect(bar(page).getByRole('radio', { name: 'Spar Auswahl E2E' })).toBeChecked()
    await expect(page.getByText('Spar Buchung E2E')).toBeVisible()
    await expect(page.getByText('Giro Buchung E2E')).toHaveCount(0)
    await expect.poll(() => accountParam(page)).toBe(String(spar.id))

    // "Alle Konten" shows the bookings of every account and is carried on to the budget planner
    await bar(page).getByRole('radio', { name: 'Alle Konten' }).click()
    await expect(page.getByText('Spar Buchung E2E')).toBeVisible()
    await expect(page.getByText('Giro Buchung E2E')).toBeVisible()
    await expect.poll(() => accountParam(page)).toBe('all')
    await page.getByRole('link', { name: 'Budget-Planer', exact: true }).click()
    await expect(page).toHaveURL(/\/budget/)
    await expect(bar(page).getByRole('radio', { name: 'Alle Konten' })).toBeChecked()

    // F5 keeps the choice on every page
    await page.reload()
    await expect(bar(page).getByRole('radio', { name: 'Alle Konten' })).toBeChecked()
    await expect.poll(() => accountParam(page)).toBe('all')
    await page.getByRole('link', { name: 'Dashboard', exact: true }).click()
    await expect(bar(page).getByRole('radio', { name: 'Alle Konten' })).toBeChecked()
  })

  test('a stored account that no longer exists is ignored; one account means no choice', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const giro = await createAccount(api, 'Einziges Konto E2E')
    await seedTransactions(user.userId, giro.id, [{ description: 'Einzel Buchung E2E', amount: 5, type: 'Expense' }])

    // a single account: nothing to choose on Transactions and Budget, the booking is shown
    await page.goto('/transactions')
    await expect(page.getByText('Einzel Buchung E2E')).toBeVisible()
    await expect(bar(page)).toHaveCount(0)

    // a second account appears; the memory of the browser points at an account that does not exist
    const spar = await api.ok<{ id: number }>('POST', '/accounts', { name: 'Zweites Konto E2E', type: 'Tagesgeld', color: '#2b8a3e', isDefault: false, currentBalance: 0 })
    await page.evaluate(([uid]) => localStorage.setItem('klarix_account_selection', JSON.stringify({ [String(uid)]: '999999' })), [user.userId])
    await page.goto('/transactions')
    await expect(bar(page).getByRole('radio', { name: 'Einziges Konto E2E' })).toBeChecked()
    await expect.poll(() => accountParam(page)).toBe(String(giro.id))

    // an address with an account of its own wins over the memory and is remembered for the next page
    await page.goto(`/transactions?account=${spar.id}`)
    await expect(bar(page).getByRole('radio', { name: 'Zweites Konto E2E' })).toBeChecked()
    await expect(page.getByText('Einzel Buchung E2E')).toHaveCount(0)
    await page.getByRole('link', { name: 'Budget-Planer', exact: true }).click()
    await expect(bar(page).getByRole('radio', { name: 'Zweites Konto E2E' })).toBeChecked()
  })
})
