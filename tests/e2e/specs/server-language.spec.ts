// The server answers in the UI language: the client sends Accept-Language ("de" or "en") on every request (also on the silent refresh), the server
// writes `message` and `fields.*` from its DE/EN catalogue, sets Content-Language and falls back to German. This spec checks the API directly and the
// answers as the user sees them at a field and in the error notice, in German and English, with nothing moving.
import type { Locator, Page } from '@playwright/test'
import { ADMIN } from '../scripts/config.ts'
import { USER_PASSWORD, adminClient, createAccount } from '../support/api.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, fieldMessage } from '../support/ui.ts'
import { wrongPassword } from '../support/secrets.ts'

/** The wordings of the catalogue (backend/Localization) that the specs rely on. */
const SERVER = {
  de: {
    credentials: 'Benutzername oder Passwort falsch.',
    taken: 'Benutzername ist bereits vergeben.',
    mixed: 'Benutzername darf nicht Buchstaben aus verschiedenen Schriften mischen (z. B. lateinische und kyrillische oder griechische Buchstaben), weil sie sich zum Verwechseln ähnlich sehen können.',
    account: (id: number) => `Das gewählte Konto (Id ${id}) wurde nicht gefunden oder gehört nicht zu dir.`,
    signIn: 'Bitte melde dich an.',
    noPermission: 'Dafür fehlt dir die Berechtigung.',
    unknownAddress: 'Diese API-Adresse gibt es nicht.',
  },
  en: {
    credentials: 'User name or password is wrong.',
    taken: 'This user name is already taken.',
    mixed: 'The user name must not mix letters from different scripts (e.g. Latin and Cyrillic or Greek letters), because they can look confusingly alike.',
    account: (id: number) => `The selected account (Id ${id}) was not found or does not belong to you.`,
    signIn: 'Please sign in.',
    noPermission: 'You do not have permission for this.',
    unknownAddress: 'This API address does not exist.',
  },
} as const

const fullwidth = (s: string) => s.replace(/[a-z0-9]/g, (c) => String.fromCharCode(c.charCodeAt(0) + 0xfee0))
const token = () => `${Date.now().toString(36).slice(-5)}${Math.floor(Math.random() * 46_656).toString(36).padStart(3, '0')}`
/** Latin letters around a Cyrillic "a" (U+0430). */
const mixedName = (suffix: string) => `p${String.fromCharCode(0x430)}ul-${suffix}`

test.describe('API: the language of the answers', () => {
  test('Accept-Language decides: "en" and a browser list with English first answer in English, nothing or another language in German, and Content-Language says which', async ({ api, newUser }) => {
    const user = await newUser()
    const attempt = (headers: Record<string, string>) => api.call('POST', '/auth/login', { username: user.username, password: wrongPassword() }, headers)

    const plain = await attempt({})
    expect(plain.status).toBe(401)
    expect(plain.body.code).toBe('auth.invalid_credentials')
    expect(plain.body.message, 'no header: German, as before').toBe(SERVER.de.credentials)
    expect(plain.headers.get('content-language')).toBe('de')

    const english = await attempt({ 'Accept-Language': 'en' })
    expect(english.body.code, 'the code never changes with the language').toBe('auth.invalid_credentials')
    expect(english.body.message).toBe(SERVER.en.credentials)
    expect(english.headers.get('content-language')).toBe('en')

    const browserList = await attempt({ 'Accept-Language': 'en-GB,en;q=0.9,de;q=0.8' })
    expect(browserList.body.message).toBe(SERVER.en.credentials)
    expect(browserList.headers.get('content-language')).toBe('en')

    const french = await attempt({ 'Accept-Language': 'fr-FR' })
    expect(french.body.message, 'an unsupported language falls back to German').toBe(SERVER.de.credentials)
    expect(french.headers.get('content-language')).toBe('de')
  })

  test('401, 403 and the unknown address answer in the asked language; the German wordings are the old ones', async ({ api, newUser }) => {
    // 401 without a token
    const german401 = await api.call('GET', '/accounts')
    expect(german401.status).toBe(401)
    expect(german401.body.message).toBe(SERVER.de.signIn)
    const english401 = await api.call('GET', '/accounts', undefined, { 'Accept-Language': 'en' })
    expect(english401.body.code).toBe(german401.body.code)
    expect(english401.body.message).toBe(SERVER.en.signIn)
    expect(english401.headers.get('content-language')).toBe('en')

    // 403: a normal user asks for the user administration
    const user = await newUser()
    await api.login(user.username, user.password)
    const german403 = await api.call('GET', '/users')
    expect(german403.status).toBe(403)
    expect(german403.body.code).toBe('auth.admin_required')
    const english403 = await api.call('GET', '/users', undefined, { 'Accept-Language': 'en' })
    expect(english403.body.code).toBe('auth.admin_required')
    expect(english403.body.message).not.toBe(german403.body.message)
    expect(english403.body.message).not.toMatch(/[äöüß]/)
    expect(english403.headers.get('content-language')).toBe('en')

    // the unknown API address is a JSON 404
    const german404 = await api.call('GET', '/gibt-es-nicht')
    expect(german404.status).toBe(404)
    expect(german404.body.message).toBe(SERVER.de.unknownAddress)
    const english404 = await api.call('GET', '/gibt-es-nicht', undefined, { 'Accept-Language': 'en' })
    expect(english404.body.message).toBe(SERVER.en.unknownAddress)
  })

  test('the answers at fields (409 and 400 of the user administration, the account of a goal) are in the asked language', async ({ api, newUser }) => {
    const worker = test.info().parallelIndex
    const admin = await adminClient(worker)
    const headers = await admin.withStepUp(ADMIN.password)
    const body = (username: string) => ({ username, password: USER_PASSWORD, displayName: username, email: null, role: 'Benutzer', mustChangePassword: false })

    const base = `pt-${token()}`
    await newUser({ username: base })
    const german = await admin.call('POST', '/users', body(fullwidth(base)), headers)
    expect(german.status).toBe(409)
    expect(german.body.code).toBe('user.username_taken')
    expect(german.body.message).toBe(SERVER.de.taken)
    const english = await admin.call('POST', '/users', body(fullwidth(base)), { ...headers, 'Accept-Language': 'en' })
    expect(english.body.code).toBe('user.username_taken')
    expect(english.body.message).toBe(SERVER.en.taken)

    const mixedDe = await admin.call('POST', '/users', body(mixedName(token())), headers)
    expect(mixedDe.status).toBe(400)
    expect(mixedDe.body.message).toBe(SERVER.de.mixed)
    const mixedEn = await admin.call('POST', '/users', body(mixedName(token())), { ...headers, 'Accept-Language': 'en' })
    expect(mixedEn.body.code).toBe('user.username_mixed_scripts')
    expect(mixedEn.body.message).toBe(SERVER.en.mixed)

    // validation_failed: `fields.*` follow the language too, the codes and the field names do not
    const user = await newUser()
    const owner = await api.login(user.username, user.password)
    expect(owner.data.userId).toBe(user.userId)
    const goal = { name: 'Sprache E2E', targetAmount: 100, currentAmount: 0, deadline: null, color: '#6366f1', icon: 'savings', notes: '', accountId: 999_999_999 }
    const fieldsDe = await api.call('POST', '/goals', goal)
    expect(fieldsDe.body.code).toBe('validation_failed')
    expect(fieldsDe.body.fields.accountId).toBe(SERVER.de.account(999_999_999))
    const fieldsEn = await api.call('POST', '/goals', goal, { 'Accept-Language': 'en' })
    expect(Object.keys(fieldsEn.body.fields)).toEqual(Object.keys(fieldsDe.body.fields))
    expect(fieldsEn.body.fields.accountId).toBe(SERVER.en.account(999_999_999))
    expect(fieldsEn.headers.get('content-language')).toBe('en')
  })
})

test.describe('the client sends the UI language with every request', () => {
  test('every API request carries Accept-Language of the UI; a switch applies from the next request on; the silent refresh sends it too', async ({ page, asNewUser }) => {
    const sent: { url: string; language: string | undefined }[] = []
    page.on('request', (request) => {
      const path = new URL(request.url()).pathname
      if (path.startsWith('/api/')) sent.push({ url: path, language: request.headers()['accept-language'] })
    })
    await asNewUser({ path: '/profile' })
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(sent.length, 'the page made API requests').toBeGreaterThan(0)
    const apart = sent.filter((r) => !['/api/health'].includes(r.url) && r.language !== 'de')
    expect(apart, 'requests of the German UI without "de"').toEqual([])

    // the language switch in the user menu; the next request already says "en"
    await page.locator('.cl-usergroup .cl-usergroup-name').click()
    sent.length = 0
    await page.locator('.cl-usermenu').getByRole('radiogroup', { name: 'Sprache' }).getByRole('radio', { name: 'EN' }).click()
    await expect(page.getByRole('heading', { name: 'Settings', level: 1 })).toBeVisible()
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Settings', level: 1 })).toBeVisible()
    expect(sent.filter((r) => r.url.startsWith('/api/') && r.url !== '/api/health').every((r) => r.language === 'en'), JSON.stringify(sent)).toBe(true)

    // an unusable access token: the app asks for a new one through the refresh cookie, and that request names the language as well
    sent.length = 0
    await page.evaluate(() => localStorage.setItem('klarix_token', 'abgelaufen'))
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Settings', level: 1 })).toBeVisible()
    const refresh = sent.filter((r) => r.url === '/api/auth/refresh')
    expect(refresh.length, 'the silent refresh happened').toBeGreaterThan(0)
    expect(refresh.every((r) => r.language === 'en'), JSON.stringify(refresh)).toBe(true)
  })
})

// The answers as the user sees them, in both languages, at the desktop width and the narrowest supported one. The reserves of the fields hold the
// German and the English wording, so nothing moves in either language.
const UI = {
  de: {
    locale: 'de-DE', newUser: 'Neuer Benutzer', username: 'Benutzername', password: 'Passwort', create: 'Erstellen',
    stepUp: 'Zur Sicherheit bestätigen', yourPassword: 'Dein Passwort', confirm: 'Bestätigen',
    goalTitle: 'Neues Sparziel', goalName: /Name des Ziels/, target: 'Zielbetrag', createGoal: 'Anlegen', account: 'Konto (optional)', signIn: 'Anmelden', signInTitle: 'Anmeldung fehlgeschlagen',
  },
  en: {
    locale: 'en-GB', newUser: 'New user', username: 'Username', password: 'Password', create: 'Create',
    stepUp: 'Confirm for your security', yourPassword: 'Your password', confirm: 'Confirm',
    goalTitle: 'New savings goal', goalName: /Name of the goal/, target: 'Target amount', createGoal: 'Create', account: 'Account (optional)', signIn: 'Sign in', signInTitle: 'Sign-in failed',
  },
} as const

for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    const t = UI[language]
    const s = SERVER[language]

    test.describe(`server answers in the ${language === 'de' ? 'German' : 'English'} UI at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      /** Opens "New user" with the name typed in and the password filled; the first submit asks for the re-authentication. */
      async function openCreate(page: Page, username: string): Promise<Locator> {
        await page.getByRole('button', { name: t.newUser }).click()
        const dialog = page.getByRole('dialog', { name: t.newUser })
        await expect(dialog).toBeVisible()
        await dialog.getByLabel(t.username).click()
        await dialog.getByLabel(t.username).pressSequentially(username)
        await dialog.getByLabel(t.password, { exact: true }).fill(USER_PASSWORD)
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        return dialog
      }

      test('"New user": a duplicate name (409) and mixed scripts (400) are answered at the field in the language of the UI, and nothing moves', async ({ page, asAdmin, newUser }) => {
        const base = `pt-${token()}`
        await newUser({ username: base })
        await asAdmin('/admin?tab=users')
        const dialog = await openCreate(page, fullwidth(base))
        const idle = await snapshot(page)

        await dialog.getByRole('button', { name: t.create, exact: true }).click()
        const stepUp = page.getByRole('alertdialog', { name: t.stepUp })
        await expect(stepUp).toBeVisible()
        await stepUp.getByLabel(t.yourPassword).fill(ADMIN.password)
        await stepUp.getByRole('button', { name: t.confirm }).click()
        await expect(fieldMessage(dialog, 'username')).toHaveText(s.taken)
        await expect(errorNotice(dialog)).toHaveCount(0)
        expectNothingMoved(idle, await snapshot(page), 'duplicate name: message at the user name field')

        // another name: the message goes with the first keystroke, then the 400
        await dialog.getByLabel(t.username).fill(mixedName(token()))
        await expect(fieldMessage(dialog, 'username')).toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'duplicate name: the message is gone when the name is edited')
        await dialog.getByRole('button', { name: t.create, exact: true }).click()
        await expect(fieldMessage(dialog, 'username')).toHaveText(s.mixed)
        expectNothingMoved(idle, await snapshot(page), 'mixed scripts: message at the user name field')
      })

      test('goal dialog: the answer about an account that is not the user\'s is in the language of the UI, and nothing moves', async ({ page, asNewUser, api }) => {
        await asNewUser({ path: '/' })
        await createAccount(api, 'Sprachkonto E2E')
        await page.goto('/goals?dialog=new')
        const dialog = page.getByRole('dialog', { name: t.goalTitle })
        await expect(dialog).toBeVisible()
        await dialog.getByLabel(t.goalName).fill('Sprache')
        await dialog.getByLabel(t.target).fill('1000')
        await expect(dialog.getByLabel(t.account)).toBeEditable()
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const idle = await snapshot(page)

        // The browser cannot offer a foreign account: the request is changed on its way, the answer is the real one of the server
        let askedIn: string | undefined
        await page.route('**/api/goals', async (route) => {
          if (route.request().method() !== 'POST') return route.continue()
          askedIn = route.request().headers()['accept-language']
          const response = await route.fetch({ postData: JSON.stringify({ ...route.request().postDataJSON(), accountId: 999_999_999 }) })
          await route.fulfill({ response })
        })
        await dialog.getByRole('button', { name: t.createGoal, exact: true }).click()
        await expect(fieldMessage(dialog, 'account')).toHaveText(s.account(999_999_999))
        expect(askedIn).toBe(language)
        expectNothingMoved(idle, await snapshot(page), 'account answer at the account field')
      })

      test('sign-in with a wrong password: the notice shows the answer in the language of the UI, its copy keeps it, and nothing moves', async ({ page, newUser }) => {
        const user = await newUser()
        await page.goto('/login')
        await page.getByLabel(t.username).fill(user.username)
        await page.getByLabel(t.password, { exact: true }).fill(wrongPassword())
        await expect(page.getByRole('button', { name: t.signIn, exact: true })).toBeEnabled()
        const before = await snapshot(page)
        await page.getByRole('button', { name: t.signIn, exact: true }).click()
        const notice = errorNotice(page)
        await expect(notice).toContainText(t.signInTitle)
        await expect(notice).toContainText(s.credentials)
        await expect(notice).toContainText('auth.invalid_credentials')
        expectNothingMoved(before, await snapshot(page), 'error notice appears')
      })
    })
  }
}
