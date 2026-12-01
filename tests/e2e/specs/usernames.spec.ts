// User names are canonicalised (trimmed, Unicode NFKC) and exist only once: a look-alike spelling of a taken name is refused (409 user.username_taken),
// letters of more than one script in one name are refused (400 user.username_mixed_scripts); both answers show at the user name field of "Neuer Benutzer".
// The stored (canonical) name is what the list shows, and the sign-in takes the look-alike spelling to the plain account.
import type { Locator, Page } from '@playwright/test'
import { ADMIN } from '../scripts/config.ts'
import { ApiClient, USER_PASSWORD, adminClient, nextClientIp } from '../support/api.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, fieldMessage } from '../support/ui.ts'

/** Letters and digits as fullwidth forms (U+FF21...): NFKC turns them back into the plain ones; "-" stays ASCII. */
const fullwidth = (s: string) => s.replace(/[a-z0-9]/g, (c) => String.fromCharCode(c.charCodeAt(0) + 0xfee0))
/** A new unique lower-case token (letters and digits only). */
const token = () => `${Date.now().toString(36).slice(-5)}${Math.floor(Math.random() * 46_656).toString(36).padStart(3, '0')}`
/** Digits only (they belong to no script, so they can follow letters of any one script). */
const digits = () => `${Date.now()}${Math.floor(Math.random() * 1000)}`
const CYRILLIC_A = '\u0430'
const MIXED = (suffix: string) => `p${CYRILLIC_A}ul-${suffix}`

/** POST /users as the administrator of this worker (with step-up), without throwing: the specs look at refusals too. */
async function postUser(worker: number, username: string) {
  const admin = await adminClient(worker)
  const headers = await admin.withStepUp(ADMIN.password)
  return admin.call('POST', '/users', { username, password: USER_PASSWORD, displayName: username, email: null, role: 'Benutzer', mustChangePassword: false }, headers)
}

const TEXTS = {
  de: { newUser: 'Neuer Benutzer', username: 'Benutzername', password: 'Passwort', create: 'Erstellen', stepUp: 'Zur Sicherheit bestätigen', yourPassword: 'Dein Passwort', confirm: 'Bestätigen', mustChange: 'Passwort bei der ersten Anmeldung ändern', failed: 'Der Benutzer konnte nicht angelegt werden' },
  en: { newUser: 'New user', username: 'Username', password: 'Password', create: 'Create', stepUp: 'Confirm for your security', yourPassword: 'Your password', confirm: 'Confirm', mustChange: 'Change password at first sign-in', failed: 'The user could not be created' },
} as const

/** Opens "Neuer Benutzer" and fills user name and password (typed key by key, like a user). */
async function openCreateDialog(page: Page, language: 'de' | 'en', username: string): Promise<Locator> {
  const t = TEXTS[language]
  await page.getByRole('button', { name: t.newUser }).click()
  const dialog = page.getByRole('dialog', { name: t.newUser })
  await expect(dialog).toBeVisible()
  await dialog.getByLabel(t.username).click()
  await dialog.getByLabel(t.username).pressSequentially(username)
  await dialog.getByLabel(t.password, { exact: true }).fill(USER_PASSWORD)
  return dialog
}

/** Presses "Erstellen" and answers the re-authentication the server asks for on the first protected action of a page (the confirmation lives in the page's memory). */
async function submitCreate(page: Page, dialog: Locator, language: 'de' | 'en') {
  const t = TEXTS[language]
  await dialog.getByRole('button', { name: t.create, exact: true }).click()
  const stepUp = page.getByRole('alertdialog', { name: t.stepUp })
  await expect(stepUp).toBeVisible()
  await stepUp.getByLabel(t.yourPassword).fill(ADMIN.password)
  await stepUp.getByRole('button', { name: t.confirm }).click()
  await expect(stepUp).toBeHidden()
}

test.describe('user names: what the server says', () => {
  test('a look-alike of a taken name is refused in every direction (409 user.username_taken), also a case variant', async ({ newUser }) => {
    const worker = test.info().parallelIndex
    const base = `pt-${token()}`
    const plain = await newUser({ username: base })
    expect(plain.username).toBe(base)

    for (const [what, name] of [['fullwidth', fullwidth(base)], ['upper case', base.toUpperCase()], ['fullwidth upper case', fullwidth(base).replace(/[\uff41-\uff5a]/g, (c) => String.fromCharCode(c.charCodeAt(0) - 0x20))], ['with surrounding blanks', `  ${base}  `]] as const) {
      const result = await postUser(worker, name)
      expect(result.status, `${what}: ${JSON.stringify(result.body)}`).toBe(409)
      expect(result.body.code).toBe('user.username_taken')
    }

    // the other way round: the fullwidth spelling is created first and stored plain, then the plain one is taken
    const second = `pt-${token()}`
    const created = await postUser(worker, fullwidth(second))
    expect(created.status, JSON.stringify(created.body)).toBeLessThan(300)
    expect(created.body.username, 'the stored name is the canonical one').toBe(second)
    const again = await postUser(worker, second)
    expect(again.status).toBe(409)
    expect(again.body.code).toBe('user.username_taken')

    // a decomposed umlaut becomes the one character; the list of users holds the canonical name only
    const decomposed = `ju\u0308rgen-${token()}`
    const umlaut = await postUser(worker, decomposed)
    expect(umlaut.status, JSON.stringify(umlaut.body)).toBeLessThan(300)
    expect(umlaut.body.username).toBe(decomposed.normalize('NFKC'))
    const admin = await adminClient(worker)
    const names = (await admin.ok<{ username: string }[]>('GET', '/users')).map((u) => u.username)
    expect(names).toContain(second)
    expect(names).not.toContain(fullwidth(second))
  })

  test('letters of different scripts in one name are refused (400 user.username_mixed_scripts); a name in one script is fine', async () => {
    const worker = test.info().parallelIndex
    const mixed = await postUser(worker, MIXED(token()))
    expect(mixed.status, JSON.stringify(mixed.body)).toBe(400)
    expect(mixed.body.code).toBe('user.username_mixed_scripts')
    expect(mixed.body.message).toContain('Schriften')

    // Latin and Greek, Latin and Cyrillic in other places of the name
    for (const name of [`alpha\u03b2-${token()}`, `\u043f\u0440\u0438vet-${token()}`]) {
      const result = await postUser(worker, name)
      expect(result.status, `${name}: ${JSON.stringify(result.body)}`).toBe(400)
      expect(result.body.code).toBe('user.username_mixed_scripts')
    }

    // one script with digits and punctuation is fine: Cyrillic, Greek, and Latin with umlauts and ß
    for (const name of [`\u043f\u0440\u0438\u0432\u0435\u0442-${digits()}`, `\u03b1\u03b2\u03b3.${digits()}`, `Gr\u00fc\u00dfe-${token()}`]) {
      const result = await postUser(worker, name)
      expect(result.status, `${name}: ${JSON.stringify(result.body)}`).toBeLessThan(300)
    }
  })

  test('the sign-in takes the look-alike spelling to the plain account', async ({ newUser }) => {
    const base = `pt-${token()}`
    const user = await newUser({ username: base })
    const client = new ApiClient(nextClientIp(test.info().parallelIndex))
    const session = await client.login(fullwidth(base), user.password)
    expect(session.data.userId).toBe(user.userId)
    expect(session.data.username, 'the answer names the stored account, not what was typed').toBe(base)
    const padded = new ApiClient(nextClientIp(test.info().parallelIndex))
    expect((await padded.login(`  ${base.toUpperCase()}  `, user.password)).data.userId).toBe(user.userId)
  })
})

test.describe('user names: the dialog "Neuer Benutzer"', () => {
  test('a taken look-alike is answered at the user name field with the server text; typing the fullwidth letters is not flagged by the form', async ({ page, asAdmin, newUser }) => {
    const base = `pt-${token()}`
    await newUser({ username: base })
    await asAdmin('/admin?tab=users')
    const dialog = await openCreateDialog(page, 'de', fullwidth(base))

    // live: the form works on the canonical form, so it is not stricter than the server; no message while typing
    await expect(fieldMessage(dialog, 'username')).toBeEmpty()
    await submitCreate(page, dialog, 'de')

    const reference = await postUser(test.info().parallelIndex, fullwidth(base))
    expect(reference.status).toBe(409)
    expect(reference.body.code).toBe('user.username_taken')
    await expect(fieldMessage(dialog, 'username')).toHaveText(reference.body.message)
    // an answer at the field, not a full notice; the dialog stays open with what was typed
    await expect(errorNotice(dialog)).toHaveCount(0)
    await expect(dialog).toBeVisible()
    await expect(dialog.getByLabel('Benutzername')).toHaveValue(fullwidth(base))

    // the answer belongs to the value it was given for: one more keystroke removes it
    await dialog.getByLabel('Benutzername').pressSequentially('x')
    await expect(fieldMessage(dialog, 'username')).toBeEmpty()
  })

  test('letters of two scripts are answered at the user name field with the server text', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=users')
    const name = MIXED(token())
    const dialog = await openCreateDialog(page, 'de', name)
    await expect(fieldMessage(dialog, 'username'), 'the form does not know the script table: it stays calm while typing').toBeEmpty()
    await submitCreate(page, dialog, 'de')

    const reference = await postUser(test.info().parallelIndex, name)
    expect(reference.status).toBe(400)
    expect(reference.body.code).toBe('user.username_mixed_scripts')
    await expect(fieldMessage(dialog, 'username')).toHaveText(reference.body.message)
    await expect(errorNotice(dialog)).toHaveCount(0)
    await expect(dialog).toBeVisible()
    await dialog.getByLabel('Benutzername').fill(`paul-${token()}`)
    await expect(fieldMessage(dialog, 'username')).toBeEmpty()
  })

  test('a name typed in fullwidth letters is stored and shown in its canonical form, and the sign-in page takes the fullwidth spelling', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=users')
    const canonical = `uniq-${token()}`
    const dialog = await openCreateDialog(page, 'de', fullwidth(canonical))
    await expect(fieldMessage(dialog, 'username')).toBeEmpty()
    // a password that never has to be changed, so the sign-in below goes straight to the dashboard
    await dialog.getByRole('switch', { name: 'Passwort bei der ersten Anmeldung ändern' }).click()
    await submitCreate(page, dialog, 'de')

    // the list shows what the server stored, not what was typed
    await expect(page.getByRole('dialog', { name: 'Neuer Benutzer' })).toBeHidden()
    await expect(page.getByRole('button', { name: `Benutzer „${canonical}“ bearbeiten` })).toBeVisible()
    await expect(page.getByRole('button', { name: `Benutzer „${fullwidth(canonical)}“ bearbeiten` })).toHaveCount(0)

    // Leave the administrator's session without "Abmelden": a logout revokes every step-up confirmation of that account on the server, and the
    // other tests of this run use the same account (their API step-up would fail). Forgetting the browser's session is the same for this page.
    await page.context().clearCookies()
    await page.evaluate(() => localStorage.clear())
    await page.goto('/login')

    // sign in with the fullwidth spelling: the sign-in form takes it (no message) and reaches the plain account
    await page.getByLabel('Benutzername').click()
    await page.getByLabel('Benutzername').pressSequentially(fullwidth(canonical))
    await page.getByLabel('Passwort', { exact: true }).fill(USER_PASSWORD)
    await expect(fieldMessage(page, 'username')).toBeEmpty()
    await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(page.getByRole('button', { name: new RegExp(canonical) })).toBeVisible()
  })
})

// Look-alike rules N1: the four invisible Hangul filler letters are not allowed (the shared pattern of GET /api/auth/rules, so the form knows it too),
// three letter pairs that upper-casing leaves apart are one name (dotless i, dotted capital I, capital sharp s), digits of other scripts count with
// their script, and the phonetic Latin letters are a script group of their own.
const FILLERS = ['ᅟ', 'ᅠ', 'ㅤ', 'ﾠ']

test.describe('user names: look-alike rules N1', () => {
  test('the four invisible Hangul filler letters are refused anywhere in a name (400 user.username_invalid); the rule is the shared pattern', async ({ api }) => {
    const worker = test.info().parallelIndex
    const rules = (await api.call('GET', '/auth/rules')).body.username
    expect(rules.pattern, 'the pattern the browser gets names the fillers').toContain('(?!.*[')
    for (const filler of FILLERS) expect(rules.pattern).toContain(filler)
    for (const filler of FILLERS) {
      for (const name of [`fill-${token()}${filler}`, `${filler}fill-${token()}`, `fi${filler}ll-${token()}`]) {
        const result = await postUser(worker, name)
        expect(result.status, `U+${filler.codePointAt(0)!.toString(16)} in ${JSON.stringify(name)}: ${JSON.stringify(result.body)}`).toBe(400)
        expect(result.body.code).toBe('user.username_invalid')
      }
    }
  })

  test('typing a filler letter shows the character rule at once, before any blur or click (the form has the shared pattern)', async ({ page, asAdmin }) => {
    await asAdmin('/admin?tab=users')
    const dialog = await openCreateDialog(page, 'de', `fill-${token()}`)
    await expect(fieldMessage(dialog, 'username')).toBeEmpty()
    await dialog.getByLabel('Benutzername').pressSequentially('ㅤ')
    await expect(fieldMessage(dialog, 'username')).toHaveText('Benutzername darf nur Buchstaben, Ziffern und . _ - @ enthalten.')
    // one more character does not hide it, deleting the filler does
    await dialog.getByLabel('Benutzername').press('Backspace')
    await expect(fieldMessage(dialog, 'username')).toBeEmpty()
  })

  test('dotless i, dotted capital I and capital sharp s are the same name as i, I and ß (409 user.username_taken)', async ({ newUser }) => {
    const worker = test.info().parallelIndex
    const id = token()
    await newUser({ username: `pti-${id}` })
    await newUser({ username: `große-${id}` })
    for (const [what, name] of [
      ['dotless i', `ptı-${id}`], ['dotted capital I', `PTİ-${id}`], ['capital sharp s', `GROẞE-${id}`], ['capital sharp s next to the plain one', `groẞe-${id}`],
    ] as const) {
      const result = await postUser(worker, name)
      expect(result.status, `${what}: ${JSON.stringify(result.body)}`).toBe(409)
      expect(result.body.code).toBe('user.username_taken')
    }
  })

  test('digits of other scripts and phonetic Latin letters count as their own script: next to plain letters the name is refused (400 user.username_mixed_scripts)', async () => {
    const worker = test.info().parallelIndex
    const id = token()
    for (const [what, name] of [
      ['Arabic-Indic digit after Latin letters', `a٣-${id}`],
      ['Arabic-Indic digits before Latin letters', `٣٤-${id}`],
      ['ideographic zero after a Latin letter', `a〇-${id}`],
      ['Latin alpha of the phonetic block among Latin letters', `cɑrla-${id}`],
    ] as const) {
      const result = await postUser(worker, name)
      expect(result.status, `${what}: ${JSON.stringify(result.body)}`).toBe(400)
      expect(result.body.code).toBe('user.username_mixed_scripts')
    }
    // the ASCII digits and the punctuation of the rule belong to no script: still fine next to letters
    expect((await postUser(worker, `carla-${id}.2026_x@home`)).status).toBeLessThan(300)
  })
})

// "Nothing moves": the answers at the user name field (409 and 400) must not move anything in the dialog; the step-up dialog that comes before
// them is gone again when they show. German and English, desktop and the narrowest supported width.
for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    test.describe(`user name answers, ${language} at ${width} px`, () => {
      test.use({ locale: language === 'de' ? 'de-DE' : 'en-GB', viewport: { width, height: width === 360 ? 740 : 900 } })
      const t = TEXTS[language]

      /** The message at the field is complete: nothing is cut off at the right edge. */
      const expectComplete = async (message: Locator) => {
        const clipped = await message.evaluate((el) => {
          const bad: string[] = []
          for (const node of Array.from(el.querySelectorAll<HTMLElement>('*'))) {
            if (node.scrollWidth > node.clientWidth + 1 && getComputedStyle(node).overflowX !== 'visible') bad.push(node.className.toString())
            if (getComputedStyle(node).textOverflow === 'ellipsis') bad.push(`${node.className} (ellipsis)`)
          }
          return { bad, overflows: el.scrollWidth > el.clientWidth + 1 }
        })
        expect(clipped.bad).toEqual([])
        expect(clipped.overflows).toBe(false)
      }

      test('taken name: the answer at the user name field comes and goes without moving the dialog', async ({ page, asAdmin, newUser }) => {
        const base = `pt-${token()}`
        await newUser({ username: base })
        await asAdmin('/admin?tab=users')
        const dialog = await openCreateDialog(page, language, fullwidth(base))
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const idle = await snapshot(page)

        await submitCreate(page, dialog, language)
        await expect(fieldMessage(dialog, 'username')).not.toBeEmpty()
        await expect(errorNotice(dialog)).toHaveCount(0)
        expectNothingMoved(idle, await snapshot(page), 'taken: message at the user name field')
        await expectComplete(fieldMessage(dialog, 'username'))

        await dialog.getByLabel(t.username).pressSequentially('x')
        await expect(fieldMessage(dialog, 'username')).toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'taken: the message is gone when the name is edited')
      })

      test('mixed scripts: the answer at the user name field comes and goes without moving the dialog', async ({ page, asAdmin }) => {
        await asAdmin('/admin?tab=users')
        const dialog = await openCreateDialog(page, language, MIXED(token()))
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const idle = await snapshot(page)

        await submitCreate(page, dialog, language)
        await expect(fieldMessage(dialog, 'username')).not.toBeEmpty()
        await expect(errorNotice(dialog)).toHaveCount(0)
        expectNothingMoved(idle, await snapshot(page), 'mixed scripts: message at the user name field')
        await expectComplete(fieldMessage(dialog, 'username'))

        await dialog.getByLabel(t.username).fill(`paul-${token()}`)
        await expect(fieldMessage(dialog, 'username')).toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'mixed scripts: the message is gone when the name is edited')
      })
    })
  }
}
