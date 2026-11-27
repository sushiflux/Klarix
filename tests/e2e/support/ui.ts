// Small helpers for the shared UI building blocks (field, error notice, dialogs). Selectors use roles and labels; the only structural
// hooks are the data attributes the Field component sets (data-field-name, data-state).
import { expect, type Locator, type Page } from '@playwright/test'

/** The wrapper of one Field by its `name`. */
export function fieldBox(scope: Page | Locator, name: string): Locator {
  return scope.locator(`[data-field-name="${name}"]`)
}

/** The live message slot of a field (the text a user sees under it). */
export function fieldMessage(scope: Page | Locator, name: string): Locator {
  return fieldBox(scope, name).locator('.cl-reserved-live')
}

/** A confirmation ("Gespeichert.") in the reserved message slot; the invisible reserve copies of the slot are not matched. */
export function successMessage(scope: Page | Locator, text: string | RegExp): Locator {
  return scope.locator('.cl-msg-success', { hasText: text })
}

/** Types like a user: one key at a time, so every keystroke goes through the live validation. */
export async function typeInto(input: Locator, text: string) {
  await input.click()
  await input.pressSequentially(text)
}

/** The error notice (role=alert) with its copy button; there may be several alerts, the one with the given text is returned. */
export function errorNotice(scope: Page | Locator, text?: string | RegExp): Locator {
  const alerts = scope.locator('.cl-notice--error[role="alert"]')
  return text ? alerts.filter({ hasText: text }) : alerts.first()
}

/** Reads the clipboard the way a user would: paste into a throwaway textarea (works on plain http, where navigator.clipboard is not available). */
export async function pasteFromClipboard(page: Page): Promise<string> {
  await page.evaluate(() => {
    const ta = document.createElement('textarea')
    ta.id = '__e2e_paste'
    ta.style.cssText = 'position:fixed;top:0;left:0;width:200px;height:80px;z-index:2147483647'
    document.body.appendChild(ta)
    ta.focus()
  })
  await page.keyboard.press('Control+V')
  const value = await page.locator('#__e2e_paste').inputValue()
  await page.evaluate(() => document.getElementById('__e2e_paste')?.remove())
  return value
}

/** Signs out through the visible button and waits for the sign-in page. */
export async function signOut(page: Page, language: 'de' | 'en' = 'de') {
  await page.getByRole('button', { name: language === 'de' ? 'Abmelden' : 'Sign out' }).click()
  await expect(page).toHaveURL(/\/login/)
}
