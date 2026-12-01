// F5 keeps the exact view: tab, selected item, open dialog and step live in the URL, not only in component state.
// Every test opens the view, reloads and expects the very same view; a few also check that the view is not "reset to an overview".
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { expect, test } from '../support/test.ts'

const url = (page: import('@playwright/test').Page) => {
  const u = new URL(page.url())
  return `${u.pathname}${u.search}`
}

test.describe('F5 keeps the view', () => {
  test('administration: the tab and an open dialog with its user', async ({ page, asAdmin, newUser }) => {
    const target = await newUser()
    await asAdmin('/admin?tab=users')
    await page.getByRole('button', { name: `Benutzer „${target.username}“ bearbeiten` }).click()
    await expect(page.getByRole('dialog', { name: new RegExp(`Benutzer bearbeiten: ${target.username}`) })).toBeVisible()
    const before = url(page)
    expect(before).toContain('tab=users')
    expect(before).toContain(`user=${target.userId}`)

    await page.reload()
    await expect(page.getByRole('dialog', { name: new RegExp(`Benutzer bearbeiten: ${target.username}`) })).toBeVisible()
    expect(url(page)).toBe(before)
    // the tab bar shows the same tab
    await page.keyboard.press('Escape')
    await expect(page.getByRole('radiogroup', { name: 'Bereiche der App-Administration' }).getByRole('radio', { name: 'Benutzer' })).toBeChecked()
  })

  test('administration: every tab survives F5', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=general')
    for (const [tab, label] of [['security', 'Sicherheit'], ['system', 'System'], ['server', 'Server'], ['log', 'Aktivitätslog'], ['general', 'Module und Ankündigung']] as const) {
      await page.getByRole('radiogroup', { name: 'Bereiche der App-Administration' }).getByRole('radio', { name: label }).click()
      // the first tab is the default: it needs no parameter
      if (tab !== 'general') await expect(page).toHaveURL(new RegExp(`tab=${tab}`))
      await page.reload()
      await expect(page.getByRole('radiogroup', { name: 'Bereiche der App-Administration' }).getByRole('radio', { name: label })).toBeChecked()
      if (tab !== 'general') expect(new URL(page.url()).searchParams.get('tab')).toBe(tab)
    }
  })

  test('categories: the tab (and the selected main category)', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/categories')
    await page.getByRole('radiogroup', { name: 'Bereich' }).getByRole('radio', { name: 'Kreditinstitute' }).click()
    await expect(page).toHaveURL(/tab=lenders/)
    await page.reload()
    await expect(page.getByRole('radiogroup', { name: 'Bereich' }).getByRole('radio', { name: 'Kreditinstitute' })).toBeChecked()

    await page.getByRole('radiogroup', { name: 'Bereich' }).getByRole('radio', { name: 'Kategorien' }).click()
    await page.getByRole('button', { name: 'Oberkategorie „Lebensmittel“ auswählen' }).click()
    const before = url(page)
    expect(before).toMatch(/[?&](parent|selected|category)=/)
    await page.reload()
    expect(url(page)).toBe(before)
    await expect(page.getByRole('button', { name: 'Oberkategorie „Lebensmittel“ auswählen' })).toHaveAttribute('aria-current', 'true')
  })

  test('transactions: the opened booking (details) and the picker', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    await seedTransactions(user.userId, account.id, [{ description: 'Reload E2E', amount: 9.99, type: 'Expense' }])
    await page.goto('/transactions')
    await page.getByRole('button', { name: 'Kategorie von „Reload E2E“ ändern' }).click()
    await expect(page.getByRole('option', { name: /Lebensmittel/ })).toBeVisible()
    const before = url(page)
    expect(before).toContain('catedit=')
    await page.reload()
    await expect(page.getByRole('option', { name: /Lebensmittel/ })).toBeVisible()
    expect(url(page)).toBe(before)
  })

  test('savings goals and loans: an open dialog', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    const account = await createAccount(api)
    // Budget planner, savings goals and loans share the account selection: each writes the resolved account into the address once (the address says what is shown)
    for (const [path, expected, title] of [
      ['/goals?dialog=new', `/goals?dialog=new&account=${account.id}`, 'Neues Sparziel'],
      ['/debts?dialog=new', `/debts?dialog=new&account=${account.id}`, 'Neuer Kredit'],
      ['/budget?dialog=new', `/budget?dialog=new&account=${account.id}`, 'Neues Budget'],
    ] as const) {
      await page.goto(path)
      await expect(page.getByRole('dialog', { name: title })).toBeVisible()
      await expect.poll(() => url(page)).toBe(expected)
      await page.reload()
      await expect(page.getByRole('dialog', { name: title })).toBeVisible()
      expect(url(page)).toBe(expected)
    }
  })

  test('accounts: the add dialog keeps its step', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/accounts?dialog=add&step=access' })
    await expect(page.getByRole('dialog', { name: 'Konto hinzufügen' })).toBeVisible()
    await page.reload()
    await expect(page.getByRole('dialog', { name: 'Konto hinzufügen' })).toBeVisible()
    expect(url(page)).toContain('step=access')
  })

  test('my account and about: the two-factor dialog and the licence list', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=security' })
    await page.getByRole('button', { name: 'Aktivieren' }).click()
    await expect(page.getByRole('dialog', { name: 'Zwei-Faktor-Authentifizierung einrichten' })).toBeVisible()
    const before = url(page)
    expect(before).toContain('dialog=2fa')
    expect(before).toContain('tab=security')
    await page.reload()
    await expect(page.getByRole('dialog', { name: 'Zwei-Faktor-Authentifizierung einrichten' })).toBeVisible()
    expect(url(page)).toBe(before)

    // the old address of the About page leads to the tab "Hilfe und Info"
    await page.goto('/about')
    await expect(page).toHaveURL(/\/profile\?tab=help/)
    await page.getByRole('button', { name: 'Lizenzliste anzeigen' }).click()
    await expect(page).toHaveURL(/licenses=1/)
    await page.reload()
    await expect(page.getByRole('button', { name: 'Lizenzliste ausblenden' })).toBeVisible()
  })

  test('the sidebar: a collapsed rail stays collapsed', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile' })
    await page.getByRole('button', { name: 'Seitenleiste einklappen' }).click()
    await expect(page.getByRole('button', { name: 'Seitenleiste ausklappen' })).toBeVisible()
    await page.reload()
    await expect(page.getByRole('button', { name: 'Seitenleiste ausklappen' })).toBeVisible()
    expect(url(page)).toBe('/profile')
  })

  test('saving never moves the user: a saved payment method leaves the page and the tab as they were', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/categories?tab=payment-methods')
    await page.getByRole('button', { name: 'Neue Zahlungsart' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neue Zahlungsart' })
    await dialog.getByLabel('Name').fill('E2E Karte')
    await dialog.getByRole('button', { name: 'Speichern' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByText('E2E Karte')).toBeVisible()
    // same page, same tab
    expect(url(page)).toBe('/categories?tab=payment-methods')
  })
})
