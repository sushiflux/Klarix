// The core journeys of the finance pages: accounts, transactions, categories, budget, savings goals, loans.
// Transactions come from the bank only (manual entry was removed on purpose), so they are seeded in the database and edited in the UI.
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, fieldMessage, typeInto } from '../support/ui.ts'
import { randomPin } from '../support/secrets.ts'

test.describe('accounts', () => {
  test('an account is created through the bank dialog, the failed first fetch is reported completely, then the account is edited', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/accounts' })
    await expect(page.getByText('Übersicht aller angelegten Konten')).toBeVisible()

    await page.getByRole('button', { name: /Konto hinzufügen/ }).first().click()
    const dialog = page.getByRole('dialog', { name: 'Konto hinzufügen' })
    await expect(dialog).toBeVisible()
    expect(new URL(page.url()).searchParams.get('dialog')).toBe('add')

    // step 1: a bank that is not in the list
    await dialog.getByLabel('Bankname').fill('E2E Testbank')
    await dialog.getByLabel('Bankname').press('Escape')
    await dialog.getByLabel('BLZ', { exact: false }).first().fill('12345678')
    // nothing listens there: the first fetch fails at once with "connection refused"
    await dialog.getByLabel('FinTS-URL').fill('https://127.0.0.1:1/fints')
    await dialog.getByRole('button', { name: 'Weiter' }).click()

    // step 2 is in the URL, so F5 keeps the step
    await expect.poll(() => new URL(page.url()).searchParams.get('step')).toBe('access')
    await page.reload()
    await expect(page.getByRole('dialog', { name: 'Konto hinzufügen' })).toBeVisible()
    await expect(page.getByLabel('Online-Banking-Benutzername')).toBeVisible()

    await page.getByLabel('Online-Banking-Benutzername').fill('e2e-bankuser')
    await page.getByLabel('PIN').fill(randomPin())
    // live validation of the IBAN on the keystroke
    // a first character that cannot start an IBAN is flagged at once (an unfinished one, like "D", stays calm)
    await typeInto(page.getByLabel('IBAN'), '1')
    await expect(fieldMessage(page, 'iban')).not.toBeEmpty()
    await page.getByLabel('IBAN').fill('DE89370400440532013000')
    await expect(fieldMessage(page, 'iban')).toBeEmpty()
    await page.getByLabel('Kontoname (optional)').fill('E2E Konto')
    await page.getByRole('dialog').getByRole('button', { name: 'Konto hinzufügen', exact: true }).click()

    // the account exists, the first fetch failed: complete, copyable message with the error code
    const notice = errorNotice(page, 'Synchronisation fehlgeschlagen')
    await expect(notice).toBeVisible({ timeout: 30_000 })
    // a bank host that refuses the connection is an expected failure with its own code (since wave 6), not the generic bank.sync_failed
    await expect(notice).toContainText('bank.unreachable')
    await expect(notice).toContainText('127.0.0.1')
    await expect(notice.getByRole('button', { name: 'Kopieren' })).toBeVisible()
    await page.getByRole('dialog').getByRole('button', { name: 'Schließen', exact: true }).click()

    await expect(page.getByText('E2E Konto', { exact: true })).toBeVisible()
    expect(new URL(page.url()).pathname).toBe('/accounts')

    // edit: the dialog is in the URL too
    await page.getByRole('button', { name: 'Konto „E2E Konto“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Konto bearbeiten' })
    await expect(edit).toBeVisible()
    expect(new URL(page.url()).searchParams.get('dialog')).toBe('edit')
    await edit.getByLabel('Name').fill('E2E Konto umbenannt')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByText('E2E Konto umbenannt', { exact: true })).toBeVisible()
    await page.reload()
    await expect(page.getByText('E2E Konto umbenannt', { exact: true })).toBeVisible()
  })

  test('deleting an account asks first in an own dialog; cancelling keeps it, confirming removes it and the finance pages close again', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api, 'Loeschkonto E2E')
    await page.goto('/accounts')
    await page.getByRole('button', { name: 'Konto „Loeschkonto E2E“ löschen' }).click()
    const confirm = page.getByRole('alertdialog')
    await expect(confirm).toContainText('Loeschkonto E2E')
    // the destructive action focuses "Abbrechen" and says what is deleted
    await expect(confirm.getByRole('button', { name: 'Abbrechen' })).toBeFocused()
    await confirm.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(page.getByText('Loeschkonto E2E', { exact: true })).toBeVisible()

    await page.getByRole('button', { name: 'Konto „Loeschkonto E2E“ löschen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByText('Loeschkonto E2E', { exact: true })).toHaveCount(0)
    await page.goto('/goals')
    await expect(page).toHaveURL(/\/accounts/)
  })

  test('without an account the finance pages lead to the accounts page and the dashboard shows its empty state', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/' })
    await expect(page.getByRole('heading', { name: 'Noch kein Konto angelegt' })).toBeVisible()
    for (const path of ['/transactions', '/budget', '/goals', '/debts', '/categories']) {
      await page.goto(path)
      await expect(page).toHaveURL(/\/accounts/)
    }
  })
})

test.describe('transactions', () => {
  test('a booking gets another category in the picker; the picker is in the URL and the change survives F5', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    await seedTransactions(user.userId, account.id, [
      { description: 'Supermarkt E2E', amount: 42.5, type: 'Expense' },
      { description: 'Gehalt E2E', amount: 2000, type: 'Income' },
    ])
    await page.goto('/transactions')
    await expect(page.getByText('Supermarkt E2E')).toBeVisible()
    await expect(page.getByText('Gehalt E2E')).toBeVisible()

    await page.getByRole('button', { name: 'Kategorie von „Supermarkt E2E“ ändern' }).click()
    await expect.poll(() => new URL(page.url()).searchParams.has('catedit')).toBe(true)
    await page.getByRole('option', { name: /Lebensmittel/ }).click()
    await expect(page.getByRole('button', { name: 'Kategorie von „Supermarkt E2E“ ändern' })).toContainText('Lebensmittel')
    // saving a change keeps the page and the list as it was
    expect(new URL(page.url()).pathname).toBe('/transactions')
    await expect(page.getByText('Gehalt E2E')).toBeVisible()

    await page.reload()
    await expect(page.getByRole('button', { name: 'Kategorie von „Supermarkt E2E“ ändern' })).toContainText('Lebensmittel')
  })

  test('the details of a booking open in the list, are in the URL and survive F5; the filter narrows the list', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    await seedTransactions(user.userId, account.id, [
      { description: 'Tanken E2E', amount: 60, type: 'Expense' },
      { description: 'Zinsen E2E', amount: 1.2, type: 'Income' },
    ])
    await page.goto('/transactions')
    await page.getByRole('button', { name: 'Weitere Aktionen für „Tanken E2E“' }).click()
    await page.getByRole('menuitem', { name: 'Details anzeigen' }).click()
    await expect.poll(() => new URL(page.url()).searchParams.has('detail')).toBe(true)
    await expect(page.getByText('Keine SEPA-Referenzen')).toBeVisible()
    await page.reload()
    await expect(page.getByText('Keine SEPA-Referenzen')).toBeVisible()

    await page.getByRole('radio', { name: 'Einnahmen' }).click()
    await expect(page.getByText('Zinsen E2E')).toBeVisible()
    await expect(page.getByText('Tanken E2E')).toHaveCount(0)
  })
})

test.describe('categories', () => {
  test('two categories created in a row in the picker start with different colours', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const account = await createAccount(api)
    await seedTransactions(user.userId, account.id, [{ description: 'Buchhandlung E2E', amount: 19.9, type: 'Expense' }])
    await page.goto('/transactions')

    const change = page.getByRole('button', { name: 'Kategorie von „Buchhandlung E2E“ ändern' })
    const colours: string[] = []
    for (const name of ['E2E Farbe eins', 'E2E Farbe zwei']) {
      await change.click()
      await page.getByRole('button', { name: 'Neue Kategorie anlegen' }).click()
      await page.getByLabel('Name der Kategorie').fill(name)
      colours.push(await page.getByLabel('Farbe', { exact: true }).inputValue())
      await page.getByRole('button', { name: 'Anlegen', exact: true }).click()
      await expect(change).toContainText(name)
    }

    expect(colours[0]).toMatch(/^#[0-9a-f]{6}$/)
    expect(colours[1]).not.toBe(colours[0])
    // what the form showed is what was saved
    const saved = await api.ok<{ name: string; color: string }[]>('GET', '/categories')
    expect(['E2E Farbe eins', 'E2E Farbe zwei'].map((name) => saved.find((c) => c.name === name)?.color)).toEqual(colours)
  })

  test('tabs live in the URL; a main category is created, edited and deleted with an own confirm dialog', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/categories')
    const tabs = page.getByRole('radiogroup', { name: 'Bereich' })
    await expect(tabs.getByRole('radio', { name: 'Kategorien' })).toBeChecked()

    await tabs.getByRole('radio', { name: 'Zahlungsarten' }).click()
    await expect(page).toHaveURL(/tab=payment-methods/)
    await page.reload()
    await expect(page.getByRole('radiogroup', { name: 'Bereich' }).getByRole('radio', { name: 'Zahlungsarten' })).toBeChecked()
    await page.getByRole('radiogroup', { name: 'Bereich' }).getByRole('radio', { name: 'Kategorien' }).click()

    await page.getByRole('button', { name: 'Neue Oberkategorie' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neue Kategorie' })
    await expect(dialog).toBeVisible()
    expect(new URL(page.url()).searchParams.get('dialog')).toBe('new')
    // an empty name is flagged on the keystroke that empties it
    await typeInto(dialog.getByLabel('Name'), 'E2E Haustier')
    await dialog.getByLabel('Name').fill('')
    await expect(fieldMessage(dialog, 'name')).toContainText('Pflichtfeld')
    await dialog.getByLabel('Name').pressSequentially('E2E Haustier')
    await dialog.getByRole('button', { name: 'Speichern' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('button', { name: 'Oberkategorie „E2E Haustier“ auswählen' })).toBeVisible()

    // rename
    await page.getByRole('button', { name: 'Kategorie „E2E Haustier“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Kategorie bearbeiten' })
    await edit.getByLabel('Name').fill('E2E Haustiere')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByRole('button', { name: 'Oberkategorie „E2E Haustiere“ auswählen' })).toBeVisible()

    // delete: own confirm dialog (role alertdialog), cancel keeps it, confirm removes it
    await page.getByRole('button', { name: 'Kategorie „E2E Haustiere“ löschen' }).click()
    const confirm = page.getByRole('alertdialog')
    await expect(confirm).toContainText('E2E Haustiere')
    await confirm.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(confirm).toBeHidden()
    await expect(page.getByRole('button', { name: 'Oberkategorie „E2E Haustiere“ auswählen' })).toBeVisible()
    await page.getByRole('button', { name: 'Kategorie „E2E Haustiere“ löschen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByRole('button', { name: 'Oberkategorie „E2E Haustiere“ auswählen' })).toHaveCount(0)
  })
})

test.describe('budget', () => {
  test('a budget is set for a category, edited and deleted; the dialog is in the URL', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/budget')
    await page.getByRole('button', { name: 'Budget hinzufügen' }).first().click()
    await expect(page.getByRole('dialog', { name: 'Neues Budget' })).toBeVisible()
    expect(new URL(page.url()).searchParams.get('dialog')).toBe('new')

    // F5 with the dialog open keeps the dialog
    await page.reload()
    const dialog = page.getByRole('dialog', { name: 'Neues Budget' })
    await expect(dialog).toBeVisible()

    await dialog.getByRole('radio', { name: /Lebensmittel/ }).click()
    const amount = dialog.getByLabel(/Monatliches Budget/)
    await typeInto(amount, '250,5x')
    await expect(fieldMessage(dialog, 'amount')).not.toBeEmpty()
    await amount.fill('250,50')
    await expect(fieldMessage(dialog, 'amount')).toBeEmpty()
    await dialog.getByRole('button', { name: 'Speichern' }).click()

    const card = page.getByRole('button', { name: 'Budget „Lebensmittel“ bearbeiten' })
    await expect(card).toBeVisible()
    await expect(page.getByText('250,50 €').first()).toBeVisible()

    await card.click()
    const edit = page.getByRole('dialog', { name: 'Budget bearbeiten' })
    await edit.getByLabel(/Monatliches Budget/).fill('300')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByText('300 €').first()).toBeVisible()

    await page.getByRole('button', { name: 'Budget „Lebensmittel“ löschen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByText(/ist noch kein Budget festgelegt/)).toBeVisible()
  })
})

test.describe('savings goals', () => {
  test('a goal is created with live validation, receives a deposit, is edited and deleted', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/goals')
    await page.getByRole('button', { name: 'Erstes Ziel anlegen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neues Sparziel' })
    await expect(dialog).toBeVisible()

    // every message is visible on the keystroke
    await typeInto(dialog.getByLabel(/Name des Ziels/), 'Urlaub')
    await typeInto(dialog.getByLabel('Zielbetrag'), '12x')
    await expect(fieldMessage(dialog, 'target')).not.toBeEmpty()
    await dialog.getByLabel('Zielbetrag').fill('1000,555')
    await expect(fieldMessage(dialog, 'target')).toContainText('2')
    await dialog.getByLabel('Zielbetrag').fill('1000')
    await expect(fieldMessage(dialog, 'target')).toBeEmpty()
    await dialog.getByLabel('Bereits gespart').fill('100')
    await dialog.getByRole('button', { name: 'Anlegen' }).click()
    await expect(dialog).toBeHidden()

    const goal = page.getByRole('button', { name: 'Auf Sparziel „Urlaub“ einzahlen' })
    await expect(goal).toBeVisible()
    await expect(page.getByText('100,00 €').first()).toBeVisible()

    await goal.click()
    const deposit = page.getByRole('dialog', { name: /Einzahlen/ })
    await typeInto(deposit.getByLabel('Einzahlungsbetrag'), '0')
    await deposit.getByLabel('Einzahlungsbetrag').fill('50')
    await deposit.getByRole('button', { name: 'Einzahlen', exact: true }).click()
    await expect(page.getByText('150,00 €').first()).toBeVisible()

    await page.getByRole('button', { name: 'Sparziel „Urlaub“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Ziel bearbeiten' })
    await edit.getByLabel(/Name des Ziels/).fill('Urlaub 2027')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByText('Urlaub 2027')).toBeVisible()

    await page.getByRole('button', { name: 'Sparziel „Urlaub 2027“ löschen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByText('Noch keine Sparziele')).toBeVisible()
  })

  test('an amount the server refuses is shown at its field with the server text, and goes away when the field is edited', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/goals?dialog=new')
    const dialog = page.getByRole('dialog', { name: 'Neues Sparziel' })
    await expect(dialog).toBeVisible()
    await dialog.getByLabel(/Name des Ziels/).fill('Server sagt nein')
    await dialog.getByLabel('Zielbetrag').fill('1000')

    // The form itself accepts 1000; the request is changed on its way to an invalid amount, so the answer is the real one of the server
    let serverAnswer: { code: string; fields: Record<string, string> } | undefined
    await page.route('**/api/goals', async (route) => {
      if (route.request().method() !== 'POST') return route.continue()
      const body = route.request().postDataJSON()
      const response = await route.fetch({ postData: JSON.stringify({ ...body, targetAmount: -5 }) })
      serverAnswer = await response.json()
      await route.fulfill({ response })
    })
    await dialog.getByRole('button', { name: 'Anlegen' }).click()

    await expect(fieldMessage(dialog, 'target')).not.toBeEmpty()
    expect(serverAnswer?.code).toBe('validation_failed')
    await expect(fieldMessage(dialog, 'target')).toHaveText(serverAnswer!.fields.targetAmount)
    await expect(dialog).toBeVisible()

    // the answer belongs to the value it was given for: editing the field removes it
    await dialog.getByLabel('Zielbetrag').pressSequentially('0')
    await expect(fieldMessage(dialog, 'target')).toBeEmpty()
  })
})

test.describe('loans', () => {
  test('a loan is created, a payment is booked, the loan is edited and deleted', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/debts')
    await page.getByRole('button', { name: 'Ersten Kredit erfassen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neuer Kredit' })
    await expect(dialog).toBeVisible()

    await dialog.getByLabel('Bezeichnung').fill('Autokredit E2E')
    await dialog.getByLabel('Ursprünglicher Betrag').fill('10000')
    await typeInto(dialog.getByLabel(/Jahreszinssatz/), '-1')
    await expect(fieldMessage(dialog, 'rate')).not.toBeEmpty()
    await dialog.getByLabel(/Jahreszinssatz/).fill('3,99')
    await expect(fieldMessage(dialog, 'rate')).toBeEmpty()
    await dialog.getByLabel('Monatliche Rate').fill('250')
    await dialog.getByLabel('Startdatum').fill('2026-01-15')
    await dialog.getByRole('button', { name: 'Anlegen' }).click()
    await expect(dialog).toBeHidden()

    await expect(page.getByText('Autokredit E2E')).toBeVisible()
    await page.getByRole('button', { name: 'Zahlung für Kredit „Autokredit E2E“ buchen' }).click()
    const pay = page.getByRole('dialog', { name: /Zahlung/ })
    await pay.getByLabel('Zahlungsbetrag').fill('250')
    await pay.getByRole('button', { name: 'Zahlung buchen' }).click()
    await expect(pay).toBeHidden()
    await expect(page.getByText(/getilgt/).first()).toBeVisible()

    await page.getByRole('button', { name: 'Kredit „Autokredit E2E“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Kredit bearbeiten' })
    await edit.getByLabel('Bezeichnung').fill('Autokredit E2E neu')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByText('Autokredit E2E neu')).toBeVisible()

    await page.getByRole('button', { name: 'Kredit „Autokredit E2E neu“ löschen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByText('Keine Kredite erfasst')).toBeVisible()
  })
})
