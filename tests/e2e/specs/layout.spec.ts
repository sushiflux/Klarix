// "Nothing moves": when a message appears, changes or disappears, nothing else on the page moves or changes size, and the page never gets wider
// than the window. Checked in German and English (German is longer), on a desktop width and at the narrowest supported width (360 px).
import { createAccount, USER_PASSWORD } from '../support/api.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, fieldMessage, securityTabLoaded, typeInto } from '../support/ui.ts'
import { filler, randomPassword, wrongPassword } from '../support/secrets.ts'

const TEXTS = {
  de: {
    locale: 'de-DE', username: 'Benutzername', password: 'Passwort', signIn: 'Anmelden', copy: 'Kopieren', copied: 'Kopiert',
    current: 'Aktuelles Passwort', next: 'Neues Passwort', repeat: 'Neues Passwort wiederholen', change: 'Passwort ändern', saved: 'Passwort geändert.',
    save: 'Speichern', savedProfile: 'Gespeichert.', newGoal: 'Neues Sparziel', target: 'Zielbetrag', name: /Name des Ziels/, create: 'Anlegen',
  },
  en: {
    locale: 'en-GB', username: 'Username', password: 'Password', signIn: 'Sign in', copy: 'Copy', copied: 'Copied',
    current: 'Current password', next: 'New password', repeat: 'Repeat new password', change: 'Change password', saved: 'Password changed.',
    save: 'Save', savedProfile: 'Saved.', newGoal: 'New savings goal', target: 'Target amount', name: /Name of the goal/, create: 'Create',
  },
} as const

for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    const t = TEXTS[language]

    test.describe(`${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      // @headless: the copy button writes the real clipboard, which a visible run never touches (see playwright.config.ts)
      test('sign-in: a failed attempt shows its notice, the copy button changes its label, nothing around moves', { tag: '@headless' }, async ({ page, newUser }) => {
        const user = await newUser()
        await page.goto('/login')
        await page.getByLabel(t.username).fill(user.username)
        await page.getByLabel(t.password, { exact: true }).fill(wrongPassword())
        await expect(page.getByRole('button', { name: t.signIn, exact: true })).toBeEnabled()
        const before = await snapshot(page)

        await page.getByRole('button', { name: t.signIn, exact: true }).click()
        const notice = errorNotice(page)
        await expect(notice).toBeVisible()
        const withNotice = await snapshot(page)
        expectNothingMoved(before, withNotice, 'error notice appears')

        await notice.getByRole('button', { name: t.copy }).click()
        await expect(notice.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
        expectNothingMoved(withNotice, await snapshot(page), '"copied" replaces the label of the copy button')
        await expect(notice.locator('.cl-copy-btn[data-state="idle"]')).toBeVisible()
        expectNothingMoved(withNotice, await snapshot(page), 'the label returns')

        // the message is complete: nothing is cut off at the right edge, whatever the width
        const clipped = await notice.evaluate((el) => {
          const bad: string[] = []
          for (const node of Array.from(el.querySelectorAll<HTMLElement>('*'))) {
            if (node.scrollWidth > node.clientWidth + 1 && getComputedStyle(node).overflowX !== 'visible') bad.push(node.className)
            if (getComputedStyle(node).textOverflow === 'ellipsis') bad.push(`${node.className} (ellipsis)`)
          }
          return { bad, overflows: el.scrollWidth > el.clientWidth + 1 }
        })
        expect(clipped.bad).toEqual([])
        expect(clipped.overflows).toBe(false)
      })

      test('own password form: live messages come and go in their reserved room', async ({ page, asNewUser }) => {
        await asNewUser({ path: '/profile?tab=security' })
        const form = page.getByRole('region', { name: t.change })
        await expect(form).toBeVisible()
        // the sections below the form grow once their data is in: measure the finished page, not a half-drawn one
        await securityTabLoaded(page, language)
        const idle = await snapshot(page)

        await typeInto(form.getByLabel(t.next, { exact: true }), filler(3))
        await expect(fieldMessage(form, 'next')).not.toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'rule message under the new password')

        await typeInto(form.getByLabel(t.repeat), 'x')
        await expect(fieldMessage(form, 'repeat')).not.toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'mismatch message under the repeat')

        const chosen = randomPassword()
        await form.getByLabel(t.next, { exact: true }).fill(chosen)
        await form.getByLabel(t.repeat).fill(chosen)
        await expect(fieldMessage(form, 'next')).toBeEmpty()
        await expect(fieldMessage(form, 'repeat')).toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'messages gone again')

        // a server answer at the field (wrong current password), then the success line
        await form.getByLabel(t.current).fill(wrongPassword())
        await form.getByRole('button', { name: t.change }).click()
        await expect(fieldMessage(form, 'current')).not.toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'server answer at the current password')

        await form.getByLabel(t.current).fill(USER_PASSWORD)
        await form.getByRole('button', { name: t.change }).click()
        await expect(form.locator('.cl-msg-success', { hasText: t.saved })).toBeVisible()
        expectNothingMoved(idle, await snapshot(page), 'success line')
      })

      test('profile: the confirmation line after saving does not move the form', async ({ page, asNewUser }) => {
        await asNewUser({ path: '/profile' })
        const save = page.getByRole('button', { name: t.save, exact: true })
        await expect(save).toBeVisible()
        const idle = await snapshot(page)
        await save.click()
        await expect(page.locator('.cl-msg-success', { hasText: t.savedProfile })).toBeVisible()
        expectNothingMoved(idle, await snapshot(page), 'saved line')
      })

      test('goal dialog: amount messages (live and from the server) do not move the dialog', async ({ page, asNewUser, api }) => {
        await asNewUser({ path: '/' })
        await createAccount(api)
        await page.goto('/goals?dialog=new')
        const dialog = page.getByRole('dialog', { name: t.newGoal })
        await expect(dialog).toBeVisible()
        await dialog.getByLabel(t.name).fill('Layout')
        // let the dialog finish its entrance before measuring
        await expect(dialog.getByLabel(t.target)).toBeEditable()
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const idle = await snapshot(page)

        await typeInto(dialog.getByLabel(t.target), '12x')
        await expect(fieldMessage(dialog, 'target')).not.toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'live amount message')
        await dialog.getByLabel(t.target).fill('1000')
        await expect(fieldMessage(dialog, 'target')).toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'live message gone')

        // the answer of the server at the field (request changed on its way, the answer is the server's own)
        await page.route('**/api/goals', async (route) => {
          if (route.request().method() !== 'POST') return route.continue()
          const response = await route.fetch({ postData: JSON.stringify({ ...route.request().postDataJSON(), targetAmount: -5 }) })
          await route.fulfill({ response })
        })
        await dialog.getByRole('button', { name: t.create, exact: true }).click()
        await expect(fieldMessage(dialog, 'target')).not.toBeEmpty()
        expectNothingMoved(idle, await snapshot(page), 'server message at the amount')
      })
    })
  }
}
