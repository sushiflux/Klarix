// "Einstellungen": theme, language and design (Klassisch / Leicht) apply at once and persist (tab "Darstellung"); own profile and password forms keep the user in place.
import { CHANGED_PASSWORD, USER_PASSWORD } from '../support/api.ts'
import { expect, test } from '../support/test.ts'
import { fieldMessage, successMessage, typeInto } from '../support/ui.ts'
import { filler, wrongPassword } from '../support/secrets.ts'

const html = (page: import('@playwright/test').Page, attribute: string) => page.evaluate((a) => document.documentElement.getAttribute(a), attribute)

test.describe('appearance', () => {
  test('design Klassisch/Leicht switches at once, sets html data-design and survives F5', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=appearance' })
    expect(await html(page, 'data-design')).toBe('klassisch')

    const design = page.getByRole('radiogroup', { name: 'Design' })
    await expect(design.getByRole('radio', { name: 'Klassisch' })).toBeChecked()
    await design.getByRole('radio', { name: 'Leicht' }).click()
    await expect.poll(() => html(page, 'data-design')).toBe('leicht')
    expect(await page.evaluate(() => localStorage.getItem('klarix_design'))).toBe('leicht')
    // the user stays where they are
    expect(new URL(page.url()).pathname).toBe('/profile')
    expect(new URL(page.url()).searchParams.get('tab')).toBe('appearance')

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(await html(page, 'data-design')).toBe('leicht')
    await expect(page.getByRole('radiogroup', { name: 'Design' }).getByRole('radio', { name: 'Leicht' })).toBeChecked()

    // independent of light/dark: switching the theme keeps the design
    await page.getByRole('radiogroup', { name: 'Hell oder Dunkel' }).getByRole('radio', { name: 'Dunkel' }).click()
    await expect.poll(() => html(page, 'data-theme')).toBe('dark')
    expect(await html(page, 'data-design')).toBe('leicht')

    await page.getByRole('radiogroup', { name: 'Design' }).getByRole('radio', { name: 'Klassisch' }).click()
    await expect.poll(() => html(page, 'data-design')).toBe('klassisch')
    expect(await html(page, 'data-theme')).toBe('dark')
  })

  test('theme light/dark: the choice is stored, survives F5 and wins over the system setting afterwards', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=appearance' })
    expect(await html(page, 'data-theme')).toBe('light')

    await page.getByRole('radiogroup', { name: 'Hell oder Dunkel' }).getByRole('radio', { name: 'Dunkel' }).click()
    await expect.poll(() => html(page, 'data-theme')).toBe('dark')
    expect(await page.evaluate(() => localStorage.getItem('klarix_theme'))).toBe('dark')
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(await html(page, 'data-theme')).toBe('dark')

    // the system is light, the stored choice is dark: the stored choice counts
    await page.emulateMedia({ colorScheme: 'light' })
    await page.reload()
    expect(await html(page, 'data-theme')).toBe('dark')

    await page.getByRole('radiogroup', { name: 'Hell oder Dunkel' }).getByRole('radio', { name: 'Hell' }).click()
    await expect.poll(() => html(page, 'data-theme')).toBe('light')
  })

  test('language de/en: the whole UI switches, html lang follows, the choice survives F5', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=appearance' })
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(await html(page, 'lang')).toBe('de')

    await page.getByRole('radiogroup', { name: 'Sprache' }).getByRole('radio', { name: 'EN' }).click()
    await expect(page.getByRole('heading', { name: 'Settings', level: 1 })).toBeVisible()
    await expect(page.getByRole('link', { name: 'Dashboard' })).toBeVisible()
    await expect(page.getByRole('link', { name: 'Accounts' })).toBeVisible()
    expect(await html(page, 'lang')).toBe('en')

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Settings', level: 1 })).toBeVisible()

    await page.getByRole('radiogroup', { name: 'Language' }).getByRole('radio', { name: 'DE' }).click()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(await html(page, 'lang')).toBe('de')
  })

  test('the sidebar button switches the theme, the user menu holds the language and the link to the settings', async ({ page, asNewUser }) => {
    const { user } = await asNewUser({ path: '/' })
    // light/dark: one button in the sidebar, its label names the theme a click switches to
    await page.getByRole('button', { name: 'Dunkles Design', exact: true }).click()
    await expect.poll(() => html(page, 'data-theme')).toBe('dark')
    await expect(page.getByRole('button', { name: 'Helles Design', exact: true })).toBeVisible()
    // the menu under the name has no theme bar any more
    await page.getByRole('button', { name: new RegExp(user.username) }).click()
    await expect(page.getByRole('radiogroup', { name: 'Darstellung' })).toHaveCount(0)
    await page.getByRole('radiogroup', { name: 'Sprache' }).getByRole('radio', { name: 'EN' }).click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(page.getByRole('banner').getByRole('link', { name: 'Settings' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Light theme', exact: true })).toBeVisible()
  })
})

test.describe('first start follows the system once', () => {
  test.use({ locale: 'en-GB', colorScheme: 'dark' })

  test('English browser and dark system give an English dark UI on the very first start', async ({ page }) => {
    await page.goto('/login')
    await expect(page.getByRole('heading', { name: 'Welcome back' })).toBeVisible()
    expect(await html(page, 'lang')).toBe('en')
    expect(await html(page, 'data-theme')).toBe('dark')
    // the first value is written down, so from now on only the user's own choice counts
    expect(await page.evaluate(() => localStorage.getItem('klarix_theme'))).toBe('dark')
    expect(await page.evaluate(() => localStorage.getItem('klarix_lang'))).toBe('en')
  })
})

test.describe('my account keeps the user in place', () => {
  test('saving the profile stays on the page, keeps the values and shows the confirmation without moving anything', async ({ page, asNewUser }) => {
    const { user } = await asNewUser({ path: '/profile?dialog=' })
    const name = page.getByLabel('Anzeigename')
    await expect(name).toHaveValue(user.username)

    // live validation on the first keystroke
    await name.fill('')
    await expect(fieldMessage(page, 'displayName')).toContainText('Pflichtfeld')
    await name.pressSequentially('Erika E2E')
    await expect(fieldMessage(page, 'displayName')).toBeEmpty()
    // an address that is merely unfinished ("keine-mail") stays calm; one that can no longer become valid is flagged at once
    await typeInto(page.getByLabel('E-Mail (optional)'), 'x@@y')
    await expect(fieldMessage(page, 'email')).toContainText('keine gültige E-Mail-Adresse')
    await page.getByLabel('E-Mail (optional)').fill('erika@example.com')
    await expect(fieldMessage(page, 'email')).toBeEmpty()

    const before = await page.evaluate(() => ({ path: location.pathname, scroll: document.querySelector('.cl-main')?.scrollTop ?? 0 }))
    await page.getByRole('button', { name: 'Speichern' }).click()
    await expect(successMessage(page, 'Gespeichert.')).toBeVisible()
    const after = await page.evaluate(() => ({ path: location.pathname, scroll: document.querySelector('.cl-main')?.scrollTop ?? 0 }))
    expect(after).toEqual(before)
    await expect(name).toHaveValue('Erika E2E')

    await page.reload()
    await expect(page.getByLabel('Anzeigename')).toHaveValue('Erika E2E')
    await expect(page.getByLabel('E-Mail (optional)')).toHaveValue('erika@example.com')
  })

  test('a saved display name shows up in the top bar', async ({ page, asNewUser }) => {
    const { user } = await asNewUser({ path: '/profile' })
    await expect(page.getByRole('banner').getByRole('button', { name: new RegExp(user.username) })).toBeVisible()
    // the form shows the stored name only once its request has answered; typing before that is overwritten by the answer
    await expect(page.getByLabel('Anzeigename')).toHaveValue(user.username)
    await page.getByLabel('Anzeigename').fill('Erika E2E')
    await page.getByRole('button', { name: 'Speichern' }).click()
    await expect(successMessage(page, 'Gespeichert.')).toBeVisible()
    await expect(page.getByRole('banner').getByRole('button', { name: /Erika E2E/ })).toBeVisible()
  })

  test('changing the own password stays on the page; mismatch and wrong current password are flagged at the fields', async ({ page, asNewUser, api }) => {
    const { user } = await asNewUser({ path: '/profile?tab=security' })
    const form = page.getByRole('region', { name: 'Passwort ändern' })
    const current = form.getByLabel('Aktuelles Passwort')
    const next = form.getByLabel('Neues Passwort', { exact: true })
    const repeat = form.getByLabel('Neues Passwort wiederholen')

    await typeInto(next, filler(4))
    await expect(fieldMessage(form, 'next')).toContainText('Zu kurz: 4 von mindestens 8 Zeichen.')
    await next.fill('')
    await next.pressSequentially(CHANGED_PASSWORD)
    // a repeat that is still a prefix of the new password stays calm; one that can no longer match is flagged at once
    await typeInto(repeat, CHANGED_PASSWORD.slice(0, 7))
    await expect(fieldMessage(form, 'repeat')).toBeEmpty()
    await repeat.pressSequentially('X')
    await expect(fieldMessage(form, 'repeat')).toContainText('Stimmt nicht')
    await repeat.fill(CHANGED_PASSWORD)
    await expect(fieldMessage(form, 'repeat')).toBeEmpty()

    await current.fill(wrongPassword())
    await form.getByRole('button', { name: 'Passwort ändern' }).click()
    await expect(fieldMessage(form, 'current')).not.toBeEmpty()
    await current.fill(USER_PASSWORD)
    await expect(fieldMessage(form, 'current')).toBeEmpty()
    await form.getByRole('button', { name: 'Passwort ändern' }).click()

    await expect(successMessage(form, 'Passwort geändert.')).toBeVisible()
    expect(new URL(page.url()).pathname).toBe('/profile')
    // the session of this device continues with the new token
    await page.getByRole('link', { name: 'Dashboard' }).click()
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    const login = await api.call('POST', '/auth/login', { username: user.username, password: CHANGED_PASSWORD })
    expect(login.status).toBe(200)
  })
})
