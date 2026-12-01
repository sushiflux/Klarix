// Error messages are complete and copyable: the copy button puts the complete report on the clipboard, also while the details are
// folded, with a short "Kopiert" in the same box. Read back the way a user would: pasted into a text field.
import { expect, test } from '../support/test.ts'
import { errorNotice, pasteFromClipboard } from '../support/ui.ts'
import { wrongPassword } from '../support/secrets.ts'

async function failedSignIn(page: import('@playwright/test').Page, username: string, labels: { user: string; password: string; submit: string }) {
  await page.goto('/login')
  await page.getByLabel(labels.user).fill(username)
  await page.getByLabel(labels.password, { exact: true }).fill(wrongPassword())
  await page.getByRole('button', { name: labels.submit, exact: true }).click()
  const notice = errorNotice(page)
  await expect(notice).toBeVisible()
  return notice
}

// @headless: the copy button writes the real clipboard, which a visible run never touches (see playwright.config.ts)
test.describe('error notice: copy button', { tag: '@headless' }, () => {
  test('copies the complete report while the details are folded; the details show the same facts', async ({ page, newUser }) => {
    const user = await newUser()
    const notice = await failedSignIn(page, user.username, { user: 'Benutzername', password: 'Passwort', submit: 'Anmelden' })

    // folded: headline with code and the server's message are visible, the technical facts are not
    await expect(notice).toContainText('Anmeldung fehlgeschlagen')
    await expect(notice).toContainText('Benutzername oder Passwort falsch.')
    await expect(notice.getByRole('button', { name: 'Details anzeigen' })).toHaveAttribute('aria-expanded', 'false')

    const copy = notice.getByRole('button', { name: 'Kopieren' })
    const box = await copy.boundingBox()
    await copy.click()
    await expect(notice.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
    await expect(notice.locator('.cl-copy-btn-cell[data-active="true"]')).toHaveText('Kopiert')
    // the label changes inside the same box
    expect(await copy.boundingBox()).toEqual(box)

    const report = await pasteFromClipboard(page)
    expect(report).toContain('Anmeldung fehlgeschlagen (auth.invalid_credentials)')
    expect(report).toContain('Benutzername oder Passwort falsch.')
    expect(report).toContain('Fehlercode: auth.invalid_credentials')
    expect(report).toContain('HTTP-Status: 401')
    expect(report).toMatch(/App-Version: .+ \(release\)/)
    expect(report).toMatch(/Zeit: \d{4}-\d{2}-\d{2}T/)
    const errorId = report.match(/Fehler-ID: ([0-9A-F]{10})/)?.[1]
    expect(errorId, 'the report names the error id').toBeTruthy()

    // unfolded: the same id and status are shown on the page
    await notice.getByRole('button', { name: 'Details anzeigen' }).click()
    await expect(notice.getByRole('button', { name: 'Details ausblenden' })).toHaveAttribute('aria-expanded', 'true')
    await expect(notice).toContainText(errorId!)
    await expect(notice).toContainText('401')

    // back to "Kopieren" after the confirmation
    await expect(notice.locator('.cl-copy-btn[data-state="idle"]')).toBeVisible()
  })

  test('works with the keyboard and in English', async ({ page, newUser }) => {
    const user = await newUser()
    await page.addInitScript(() => localStorage.setItem('klarix_lang', 'en'))
    const notice = await failedSignIn(page, user.username, { user: 'Username', password: 'Password', submit: 'Sign in' })
    await expect(notice).toContainText('Sign-in failed')

    await notice.getByRole('button', { name: 'Copy' }).focus()
    await page.keyboard.press('Enter')
    await expect(notice.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
    await expect(notice.locator('.cl-copy-btn-cell[data-active="true"]')).toHaveText('Copied')
    const report = await pasteFromClipboard(page)
    expect(report).toContain('Sign-in failed (auth.invalid_credentials)')
    // the server answers in the language of the UI (Accept-Language), and the copy keeps its message as it is
    expect(report).toContain('User name or password is wrong.')
    expect(report).not.toContain('Benutzername oder Passwort falsch.')
    expect(report).toContain('Error code: auth.invalid_credentials')
  })
})
