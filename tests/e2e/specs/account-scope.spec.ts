// Savings goals and loans have an optional account: the field in the dialogs, the list that follows the shared account choice (items of that
// account plus items without one), the account line on the cards, what happens when the account is deleted, the pre-selection when a loan is
// made from a booking, and what the server answers for an account that is not the user's.
import type { Locator, Page } from '@playwright/test'
import { ApiClient, createAccount, nextClientIp } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { fieldMessage } from '../support/ui.ts'

const GIRO = 'Girokonto Scope E2E'
const SPAR = 'Sparkonto Scope E2E'

const bar = (page: Page) => page.getByRole('radiogroup', { name: 'Konto auswählen' })
const accountParam = (page: Page) => new URL(page.url()).searchParams.get('account')

/** Two accounts, the first one created is the default of the selection. */
async function twoAccounts(api: ApiClient) {
  const giro = await createAccount(api, GIRO)
  const spar = await api.ok<{ id: number }>('POST', '/accounts', { name: SPAR, type: 'Tagesgeld', color: '#2b8a3e', isDefault: false, currentBalance: 300 })
  return { giro, spar }
}

const goalBody = (name: string, extra: Record<string, unknown> = {}) => ({
  name, targetAmount: 1000, currentAmount: 100, deadline: null, color: '#6366f1', icon: 'savings', notes: '', ...extra,
})
const debtBody = (name: string, extra: Record<string, unknown> = {}) => ({
  name, originalAmount: 5000, remainingAmount: 4000, interestRate: 3.5, introInterestRate: null, introMonths: null,
  monthlyPayment: 150, startDate: '2026-01-01', notes: '', color: '#6366f1', lenderId: null, ...extra,
})

interface Item { id: number; name: string; accountId?: number | null }
const names = (items: Item[]) => items.map((i) => i.name).sort()

const goalCard = (page: Page, name: string) => page.locator('.cl-goal-card', { hasText: name })
const debtCard = (page: Page, name: string) => page.locator('.cl-debt-card', { hasText: name })

/** Fills the required fields of the loan dialog (German). */
async function fillDebt(dialog: Locator, name: string) {
  await dialog.getByLabel('Bezeichnung').fill(name)
  await dialog.getByLabel('Ursprünglicher Betrag').fill('3000')
  await dialog.getByLabel(/Jahreszinssatz/).fill('4')
  await dialog.getByLabel('Monatliche Rate').fill('200')
  await dialog.getByLabel('Startdatum').fill('2026-01-15')
}

test.describe('account on savings goals and loans: lists and shared selection', () => {
  test('the goals and the loans of the selected account plus the ones without an account are listed, "Alle Konten" shows everything, and the choice is shared with the other pages', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    const { giro, spar } = await twoAccounts(api)
    await api.ok('POST', '/goals', goalBody('Ziel Giro E2E', { accountId: giro.id }))
    await api.ok('POST', '/goals', goalBody('Ziel Spar E2E', { accountId: spar.id }))
    await api.ok('POST', '/goals', goalBody('Ziel frei E2E'))
    await api.ok('POST', '/debts', debtBody('Kredit Giro E2E', { accountId: giro.id }))
    await api.ok('POST', '/debts', debtBody('Kredit Spar E2E', { accountId: spar.id }))
    await api.ok('POST', '/debts', debtBody('Kredit frei E2E'))

    // the server filter itself: the account plus the items without an account; without the parameter everything
    expect(names(await api.ok<Item[]>('GET', `/goals?accountId=${giro.id}`))).toEqual(['Ziel Giro E2E', 'Ziel frei E2E'])
    expect(names(await api.ok<Item[]>('GET', `/debts?accountId=${spar.id}`))).toEqual(['Kredit Spar E2E', 'Kredit frei E2E'])
    expect(names(await api.ok<Item[]>('GET', '/goals'))).toEqual(['Ziel Giro E2E', 'Ziel Spar E2E', 'Ziel frei E2E'])
    const free = (await api.ok<Item[]>('GET', '/goals')).find((g) => g.name === 'Ziel frei E2E')!
    expect(free.accountId ?? null, 'an item without an account carries no account id').toBeNull()

    // goals: the account created first is the default, "Alle Konten" comes last and the choice is written into the address
    await page.goto('/goals')
    await expect(bar(page).getByRole('radio')).toHaveText([GIRO, SPAR, 'Alle Konten'])
    await expect(bar(page).getByRole('radio', { name: GIRO })).toBeChecked()
    await expect.poll(() => accountParam(page)).toBe(String(giro.id))
    await expect(goalCard(page, 'Ziel Giro E2E')).toBeVisible()
    await expect(goalCard(page, 'Ziel frei E2E')).toBeVisible()
    await expect(goalCard(page, 'Ziel Spar E2E')).toHaveCount(0)
    // a card shows the name of its account, a card without an account shows no such line
    await expect(goalCard(page, 'Ziel Giro E2E').locator('.cl-card-account')).toContainText(GIRO)
    await expect(goalCard(page, 'Ziel frei E2E').locator('.cl-card-account')).toHaveCount(0)

    await bar(page).getByRole('radio', { name: SPAR }).click()
    await expect.poll(() => accountParam(page)).toBe(String(spar.id))
    await expect(goalCard(page, 'Ziel Spar E2E')).toBeVisible()
    await expect(goalCard(page, 'Ziel Spar E2E').locator('.cl-card-account')).toContainText(SPAR)
    await expect(goalCard(page, 'Ziel frei E2E')).toBeVisible()
    await expect(goalCard(page, 'Ziel Giro E2E')).toHaveCount(0)

    await bar(page).getByRole('radio', { name: 'Alle Konten' }).click()
    await expect.poll(() => accountParam(page)).toBe('all')
    await expect(page.locator('.cl-goal-card')).toHaveCount(3)

    // the choice follows through the sidebar (links without any parameter): loans show everything under "Alle Konten"
    await page.getByRole('link', { name: 'Kredite', exact: true }).click()
    await expect(page).toHaveURL(/\/debts/)
    await expect(bar(page).getByRole('radio', { name: 'Alle Konten' })).toBeChecked()
    await expect(page.locator('.cl-debt-card')).toHaveCount(3)
    await expect(debtCard(page, 'Kredit Giro E2E').locator('.cl-card-account')).toContainText(GIRO)
    await expect(debtCard(page, 'Kredit frei E2E').locator('.cl-card-account')).toHaveCount(0)

    // a choice made on the loans page is the one of the goals page, the dashboard and the transactions
    await bar(page).getByRole('radio', { name: GIRO }).click()
    await expect(debtCard(page, 'Kredit Giro E2E')).toBeVisible()
    await expect(debtCard(page, 'Kredit frei E2E')).toBeVisible()
    await expect(debtCard(page, 'Kredit Spar E2E')).toHaveCount(0)
    for (const [link, path] of [['Sparziele', /\/goals/], ['Dashboard', /:\d+\/(\?.*)?$/],['Transaktionen', /\/transactions/], ['Budget-Planer', /\/budget/]] as const) {
      await page.getByRole('link', { name: link, exact: true }).click()
      await expect(page).toHaveURL(path)
      await expect(bar(page).getByRole('radio', { name: GIRO })).toBeChecked()
    }
    await page.getByRole('link', { name: 'Sparziele', exact: true }).click()
    await expect(goalCard(page, 'Ziel Giro E2E')).toBeVisible()
    await expect(goalCard(page, 'Ziel Spar E2E')).toHaveCount(0)

    // and the other way round: a choice on the dashboard is what the goals page shows
    await page.getByRole('link', { name: 'Dashboard', exact: true }).click()
    await bar(page).getByRole('radio', { name: SPAR }).click()
    await page.getByRole('link', { name: 'Sparziele', exact: true }).click()
    await expect(bar(page).getByRole('radio', { name: SPAR }).first()).toBeChecked()
    await expect(goalCard(page, 'Ziel Spar E2E')).toBeVisible()

    // F5 keeps the choice
    await page.reload()
    await expect(bar(page).getByRole('radio', { name: SPAR })).toBeChecked()
    await expect(goalCard(page, 'Ziel Spar E2E')).toBeVisible()
  })

  test('with a single account there is nothing to choose, every goal and loan shows and the account can still be set', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    const giro = await createAccount(api, GIRO)
    await api.ok('POST', '/goals', goalBody('Ziel allein E2E', { accountId: giro.id }))
    await api.ok('POST', '/goals', goalBody('Ziel allein frei E2E'))
    await page.goto('/goals')
    await expect(page.locator('.cl-goal-card')).toHaveCount(2)
    await expect(bar(page)).toHaveCount(0)
    await expect.poll(() => accountParam(page)).toBe(String(giro.id))
    await page.getByRole('button', { name: 'Sparziel „Ziel allein frei E2E“ bearbeiten' }).click()
    const dialog = page.getByRole('dialog', { name: 'Ziel bearbeiten' })
    await expect(dialog.getByLabel('Konto (optional)').locator('option')).toHaveText(['Kein Konto', GIRO])
  })
})

test.describe('account on savings goals and loans: the dialogs', () => {
  test('goal dialog: "Kein Konto" is the first choice and the default, the chosen account is saved, kept by an edit that does not touch it, and cleared by "Kein Konto"', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    const { giro, spar } = await twoAccounts(api)
    await page.goto('/goals')
    await expect(bar(page).getByRole('radio', { name: GIRO })).toBeChecked()
    await page.getByRole('button', { name: 'Erstes Ziel anlegen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neues Sparziel' })
    const account = dialog.getByLabel('Konto (optional)')
    await expect(account.locator('option')).toHaveText(['Kein Konto', GIRO, SPAR])
    await expect(account).toHaveValue('')
    await expect(account.locator('option:checked')).toHaveText('Kein Konto')

    await dialog.getByLabel(/Name des Ziels/).fill('Ziel neu E2E')
    await dialog.getByLabel('Zielbetrag').fill('800')
    await account.selectOption({ label: SPAR })
    await dialog.getByRole('button', { name: 'Anlegen' }).click()
    await expect(dialog).toBeHidden()
    // it belongs to the savings account, so under the current-account choice (Giro) it is not listed
    await expect(goalCard(page, 'Ziel neu E2E')).toHaveCount(0)
    const saved = (await api.ok<Item[]>('GET', '/goals')).find((g) => g.name === 'Ziel neu E2E')!
    expect(saved.accountId).toBe(spar.id)
    await bar(page).getByRole('radio', { name: SPAR }).click()
    await expect(goalCard(page, 'Ziel neu E2E').locator('.cl-card-account')).toContainText(SPAR)

    // edit: the dialog starts with the saved account; a change of the name alone must not drop it (PUT replaces the stored value)
    await page.getByRole('button', { name: 'Sparziel „Ziel neu E2E“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Ziel bearbeiten' })
    await expect(edit.getByLabel('Konto (optional)').locator('option:checked')).toHaveText(SPAR)
    await edit.getByLabel(/Name des Ziels/).fill('Ziel geaendert E2E')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(edit).toBeHidden()
    await expect(goalCard(page, 'Ziel geaendert E2E')).toBeVisible()
    expect((await api.ok<Item[]>('GET', '/goals')).find((g) => g.id === saved.id)!.accountId).toBe(spar.id)

    // another account, then none
    await page.getByRole('button', { name: 'Sparziel „Ziel geaendert E2E“ bearbeiten' }).click()
    await page.getByRole('dialog', { name: 'Ziel bearbeiten' }).getByLabel('Konto (optional)').selectOption({ label: GIRO })
    await page.getByRole('dialog', { name: 'Ziel bearbeiten' }).getByRole('button', { name: 'Speichern' }).click()
    await expect(goalCard(page, 'Ziel geaendert E2E')).toHaveCount(0)
    expect((await api.ok<Item[]>('GET', '/goals')).find((g) => g.id === saved.id)!.accountId).toBe(giro.id)

    await bar(page).getByRole('radio', { name: GIRO }).click()
    await page.getByRole('button', { name: 'Sparziel „Ziel geaendert E2E“ bearbeiten' }).click()
    await page.getByRole('dialog', { name: 'Ziel bearbeiten' }).getByLabel('Konto (optional)').selectOption({ label: 'Kein Konto' })
    await page.getByRole('dialog', { name: 'Ziel bearbeiten' }).getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByRole('dialog', { name: 'Ziel bearbeiten' })).toBeHidden()
    expect((await api.ok<Item[]>('GET', '/goals')).find((g) => g.id === saved.id)!.accountId ?? null).toBeNull()
    await expect(goalCard(page, 'Ziel geaendert E2E').locator('.cl-card-account')).toHaveCount(0)
    // without an account it shows under every choice
    await bar(page).getByRole('radio', { name: SPAR }).click()
    await expect(goalCard(page, 'Ziel geaendert E2E')).toBeVisible()
  })

  test('loan dialog: the account field works like the one of the goals and survives an edit of other fields', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    const { giro, spar } = await twoAccounts(api)
    await page.goto('/debts')
    await page.getByRole('button', { name: 'Ersten Kredit erfassen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neuer Kredit' })
    const account = dialog.getByLabel('Konto (optional)')
    await expect(account.locator('option')).toHaveText(['Kein Konto', GIRO, SPAR])
    await expect(account).toHaveValue('')
    await fillDebt(dialog, 'Kredit neu E2E')
    await account.selectOption({ label: GIRO })
    await dialog.getByRole('button', { name: 'Anlegen' }).click()
    await expect(dialog).toBeHidden()
    await expect(debtCard(page, 'Kredit neu E2E').locator('.cl-card-account')).toContainText(GIRO)
    const saved = (await api.ok<Item[]>('GET', '/debts')).find((d) => d.name === 'Kredit neu E2E')!
    expect(saved.accountId).toBe(giro.id)

    await page.getByRole('button', { name: 'Kredit „Kredit neu E2E“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Kredit bearbeiten' })
    await expect(edit.getByLabel('Konto (optional)').locator('option:checked')).toHaveText(GIRO)
    await edit.getByLabel('Monatliche Rate').fill('250')
    await edit.getByRole('button', { name: 'Speichern' }).click()
    await expect(edit).toBeHidden()
    expect((await api.ok<Item[]>('GET', '/debts')).find((d) => d.id === saved.id)!.accountId).toBe(giro.id)

    await page.getByRole('button', { name: 'Kredit „Kredit neu E2E“ bearbeiten' }).click()
    await page.getByRole('dialog', { name: 'Kredit bearbeiten' }).getByLabel('Konto (optional)').selectOption({ label: SPAR })
    await page.getByRole('dialog', { name: 'Kredit bearbeiten' }).getByRole('button', { name: 'Speichern' }).click()
    await expect(debtCard(page, 'Kredit neu E2E')).toHaveCount(0)
    expect((await api.ok<Item[]>('GET', '/debts')).find((d) => d.id === saved.id)!.accountId).toBe(spar.id)

    await bar(page).getByRole('radio', { name: SPAR }).click()
    await page.getByRole('button', { name: 'Kredit „Kredit neu E2E“ bearbeiten' }).click()
    await page.getByRole('dialog', { name: 'Kredit bearbeiten' }).getByLabel('Konto (optional)').selectOption({ label: 'Kein Konto' })
    await page.getByRole('dialog', { name: 'Kredit bearbeiten' }).getByRole('button', { name: 'Speichern' }).click()
    await expect(page.getByRole('dialog', { name: 'Kredit bearbeiten' })).toBeHidden()
    expect((await api.ok<Item[]>('GET', '/debts')).find((d) => d.id === saved.id)!.accountId ?? null).toBeNull()
  })

  test('"Als Kredit hinzufügen" from a booking pre-selects the account of that booking, whatever account is selected on the page', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/' })
    const { giro, spar } = await twoAccounts(api)
    await seedTransactions(user.userId, giro.id, [{ description: 'Rate Giro E2E', amount: 120, type: 'Expense' }])
    await seedTransactions(user.userId, spar.id, [{ description: 'Rate Spar E2E', amount: 75, type: 'Expense' }])

    await page.goto('/transactions?account=all')
    await expect(bar(page).getByRole('radio', { name: 'Alle Konten' })).toBeChecked()
    await page.getByRole('button', { name: 'Weitere Aktionen für „Rate Spar E2E“' }).click()
    await page.getByRole('menuitem', { name: 'Als Kredit hinzufügen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Neuer Kredit' })
    await expect(dialog).toBeVisible()
    await expect(dialog.getByLabel('Konto (optional)').locator('option:checked')).toHaveText(SPAR)
    await dialog.getByLabel(/Jahreszinssatz/).fill('4')
    await dialog.getByRole('button', { name: 'Anlegen' }).click()
    await expect(dialog).toBeHidden()
    expect((await api.ok<Item[]>('GET', '/debts')).find((d) => d.name === 'Rate Spar E2E')!.accountId).toBe(spar.id)

    // the other booking, with the other account selected on the page: still the account of the booking
    await bar(page).getByRole('radio', { name: GIRO }).click()
    await page.getByRole('button', { name: 'Weitere Aktionen für „Rate Giro E2E“' }).click()
    await page.getByRole('menuitem', { name: 'Als Kredit hinzufügen' }).click()
    const second = page.getByRole('dialog', { name: 'Neuer Kredit' })
    await expect(second.getByLabel('Konto (optional)').locator('option:checked')).toHaveText(GIRO)
    await second.getByLabel(/Jahreszinssatz/).fill('4')
    await second.getByRole('button', { name: 'Anlegen' }).click()
    await expect(second).toBeHidden()
    expect((await api.ok<Item[]>('GET', '/debts')).find((d) => d.name === 'Rate Giro E2E')!.accountId).toBe(giro.id)
  })
})

test.describe('account on savings goals and loans: deleting an account', () => {
  test('a goal and a loan stay when their account is deleted, lose the account and show for every choice from then on', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    const { spar } = await twoAccounts(api)
    await api.ok('POST', '/goals', goalBody('Ziel Loesch E2E', { accountId: spar.id }))
    await api.ok('POST', '/debts', debtBody('Kredit Loesch E2E', { accountId: spar.id }))

    await page.goto('/accounts')
    await page.getByRole('button', { name: `Konto „${SPAR}“ löschen` }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByText(SPAR, { exact: true })).toHaveCount(0)

    // the server kept both without an account
    const goal = (await api.ok<Item[]>('GET', '/goals')).find((g) => g.name === 'Ziel Loesch E2E')
    const debt = (await api.ok<Item[]>('GET', '/debts')).find((d) => d.name === 'Kredit Loesch E2E')
    expect(goal, 'the goal must survive the deletion of its account').toBeTruthy()
    expect(debt, 'the loan must survive the deletion of its account').toBeTruthy()
    expect(goal!.accountId ?? null).toBeNull()
    expect(debt!.accountId ?? null).toBeNull()

    // and the pages show them (one account left: no bar), without an account line, and the dialog offers only the remaining account
    await page.goto('/goals')
    await expect(goalCard(page, 'Ziel Loesch E2E')).toBeVisible()
    await expect(goalCard(page, 'Ziel Loesch E2E').locator('.cl-card-account')).toHaveCount(0)
    await page.getByRole('button', { name: 'Sparziel „Ziel Loesch E2E“ bearbeiten' }).click()
    const edit = page.getByRole('dialog', { name: 'Ziel bearbeiten' })
    await expect(edit.getByLabel('Konto (optional)').locator('option')).toHaveText(['Kein Konto', GIRO])
    await expect(edit.getByLabel('Konto (optional)')).toHaveValue('')
    await edit.getByRole('button', { name: 'Abbrechen' }).click()
    await page.goto('/debts')
    await expect(debtCard(page, 'Kredit Loesch E2E')).toBeVisible()
    await expect(debtCard(page, 'Kredit Loesch E2E').locator('.cl-card-account')).toHaveCount(0)
  })
})

test.describe('account on savings goals and loans: what the server accepts', () => {
  test('an account that does not exist or belongs to someone else is refused with the message at the account field; nothing is stored; the filter leaks nothing', async ({ asNewUser, newUser, api }) => {
    await asNewUser({ path: '/' })
    const mine = await createAccount(api, GIRO)
    const stranger = await newUser()
    const other = new ApiClient(nextClientIp(test.info().parallelIndex))
    await other.login(stranger.username, stranger.password)
    const foreign = await createAccount(other, 'Fremdkonto Scope E2E')
    await other.ok('POST', '/goals', goalBody('Fremdes Ziel E2E', { accountId: foreign.id }))

    for (const [path, body] of [['goals', goalBody('Ziel fremd E2E')], ['debts', debtBody('Kredit fremd E2E')]] as const) {
      for (const accountId of [foreign.id, 999_999_999, 0, -1]) {
        const result = await api.call('POST', `/${path}`, { ...body, accountId })
        expect(result.status, `${path} with account ${accountId}`).toBe(400)
        expect(result.body.code).toBe('validation_failed')
        expect(result.body.fields.accountId).toBe(`Das gewählte Konto (Id ${accountId}) wurde nicht gefunden oder gehört nicht zu dir.`)
      }
      // together with the other field errors of the same request
      const both = await api.call('POST', `/${path}`, { ...body, name: '', accountId: foreign.id })
      expect(both.status).toBe(400)
      expect(Object.keys(both.body.fields)).toEqual(expect.arrayContaining(['name', 'accountId']))
      // not the reference error of the lender
      expect(both.body.code).not.toBe('reference.not_owned')
      expect(await api.ok<Item[]>('GET', `/${path}`), `nothing stored by the refused ${path}`).toEqual([])
    }

    // PUT refuses it too and keeps the stored value
    const goal = await api.ok<Item>('POST', '/goals', goalBody('Ziel eigen E2E', { accountId: mine.id }))
    const refused = await api.call('PUT', `/goals/${goal.id}`, goalBody('Ziel eigen E2E', { accountId: foreign.id }))
    expect(refused.status).toBe(400)
    expect(refused.body.fields.accountId).toContain('nicht gefunden')
    expect((await api.ok<Item[]>('GET', '/goals'))[0].accountId).toBe(mine.id)
    const debt = await api.ok<Item>('POST', '/debts', debtBody('Kredit eigen E2E', { accountId: mine.id }))
    const refusedDebt = await api.call('PUT', `/debts/${debt.id}`, debtBody('Kredit eigen E2E', { accountId: foreign.id }))
    expect(refusedDebt.status).toBe(400)
    expect(refusedDebt.body.fields.accountId).toContain('nicht gefunden')

    // an unfiltered or foreign-filtered list never contains the items of the other user
    expect(names(await api.ok<Item[]>('GET', '/goals'))).toEqual(['Ziel eigen E2E'])
    expect(names(await api.ok<Item[]>('GET', `/goals?accountId=${foreign.id}`)), 'a foreign account id matches none of my items').toEqual([])
  })

  // The browser cannot offer a foreign account, so the request is changed on its way; the answer is the real one of the server.
  for (const kind of ['goals', 'debts'] as const) {
    test(`${kind}: the server message about the account shows at the account field and goes when another account is chosen`, async ({ page, asNewUser, api }) => {
      await asNewUser({ path: '/' })
      const { spar } = await twoAccounts(api)
      const t = DIALOG_TEXTS.de
      const dialog = await openFilledDialog(page, kind, t)
      const answer = await submitWithForeignAccount(page, dialog, kind, t)
      await expect(fieldMessage(dialog, 'account')).toHaveText(answer.fields.accountId)
      await expect(dialog).toBeVisible()
      // the answer belongs to the choice it was given for: a new choice removes it
      await dialog.getByLabel(t.account).selectOption({ value: String(spar.id) })
      await expect(fieldMessage(dialog, 'account')).toBeEmpty()
    })
  }
})

// "Nothing moves": the server message at the account field (half the dialog's width) must fit the room the field reserved for its messages.
for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    test.describe(`account field message, ${language} at ${width} px`, () => {
      test.use({ locale: language === 'de' ? 'de-DE' : 'en-GB', viewport: { width, height: width === 360 ? 740 : 900 } })
      for (const kind of ['goals', 'debts'] as const) {
        test(`${kind}: the server message at the account field comes and goes without moving the dialog`, async ({ page, asNewUser, api }) => {
          await asNewUser({ path: '/' })
          const { spar } = await twoAccounts(api)
          const t = DIALOG_TEXTS[language]
          const dialog = await openFilledDialog(page, kind, t)
          const idle = await snapshot(page)
          await submitWithForeignAccount(page, dialog, kind, t)
          expectNothingMoved(idle, await snapshot(page), `${kind}: server message at the account field`)
          await dialog.getByLabel(t.account).selectOption({ value: String(spar.id) })
          await expect(fieldMessage(dialog, 'account')).toBeEmpty()
          expectNothingMoved(idle, await snapshot(page), `${kind}: the message is gone again`)
        })
      }
    })
  }
}

const DIALOG_TEXTS = {
  de: {
    goalTitle: 'Neues Sparziel', goalName: /Name des Ziels/, target: 'Zielbetrag', create: 'Anlegen', account: 'Konto (optional)',
    debtTitle: 'Neuer Kredit', debtName: 'Bezeichnung', original: 'Ursprünglicher Betrag', rate: /Jahreszinssatz/, monthly: 'Monatliche Rate', start: 'Startdatum',
  },
  en: {
    goalTitle: 'New savings goal', goalName: /Name of the goal/, target: 'Target amount', create: 'Create', account: 'Account (optional)',
    debtTitle: 'New loan', debtName: 'Name', original: 'Original amount', rate: /Annual interest rate/, monthly: 'Monthly instalment', start: 'Start date',
  },
} as const

/** Opens the "new" dialog of goals or loans, fills the required fields and waits until it is still. */
async function openFilledDialog(page: Page, kind: 'goals' | 'debts', t: (typeof DIALOG_TEXTS)['de' | 'en']): Promise<Locator> {
  await page.goto(`/${kind}?dialog=new`)
  const dialog = page.getByRole('dialog', { name: kind === 'goals' ? t.goalTitle : t.debtTitle })
  await expect(dialog).toBeVisible()
  if (kind === 'goals') {
    await dialog.getByLabel(t.goalName).fill('Layout Konto')
    await dialog.getByLabel(t.target).fill('1000')
  } else {
    await dialog.getByLabel(t.debtName).fill('Layout Konto')
    await dialog.getByLabel(t.original).fill('3000')
    await dialog.getByLabel(t.rate).fill('4')
    await dialog.getByLabel(t.monthly).fill('200')
    await dialog.getByLabel(t.start).fill('2026-01-15')
  }
  await expect(dialog.getByLabel(t.account)).toBeEditable()
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
  return dialog
}

/** Sends the form with an account that does not exist (the request is changed on its way) and returns the server's real answer once it shows. */
async function submitWithForeignAccount(page: Page, dialog: Locator, kind: 'goals' | 'debts', t: (typeof DIALOG_TEXTS)['de' | 'en']) {
  let answer: { code: string; fields: Record<string, string> } | undefined
  await page.route(`**/api/${kind}`, async (route) => {
    if (route.request().method() !== 'POST') return route.continue()
    const response = await route.fetch({ postData: JSON.stringify({ ...route.request().postDataJSON(), accountId: 999_999_999 }) })
    answer = await response.json()
    await route.fulfill({ response })
  })
  await dialog.getByRole('button', { name: t.create, exact: true }).click()
  await expect(fieldMessage(dialog, 'account')).not.toBeEmpty()
  expect(answer?.code).toBe('validation_failed')
  return answer!
}
