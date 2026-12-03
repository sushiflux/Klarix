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

/**
 * Resolves when the dashboard has received its data. The "Dashboard" heading is drawn before that request is answered, so a test that cuts the
 * server off (offline, maintenance) right after the heading would race with the request still in flight: when that one fails first, the full-page
 * notice is already up and covers the link the test is about to click. Start it BEFORE the navigation that loads the dashboard, await it after.
 */
export function dashboardData(page: Page) {
  return page.waitForResponse((response) => new URL(response.url()).pathname === '/api/dashboard')
}

const SECURITY_TAB = {
  // the chip holds an icon and a space before its word
  de: { twofa: 'Zwei-Faktor-Authentifizierung', twofaChip: /^\s*(Aktiv|Nicht aktiv)\s*$/, passkeys: 'Sicherheitsschlüssel und Passkeys' },
  en: { twofa: 'Two-factor authentication', twofaChip: /^\s*(Active|Not active)\s*$/, passkeys: 'Security keys and passkeys' },
} as const

/**
 * Resolves when the security tab (/profile?tab=security) has received its data. The password section is drawn at once, but the two-factor
 * section gets its status chip and its footer only when /profile/2fa/status has answered, and the passkey section its rows (or the "no keys
 * yet" row) only when /profile/webauthn has answered; both then grow and push everything below them down. A "nothing moves" snapshot taken
 * before that compares a half-drawn page with the finished one.
 */
export async function securityTabLoaded(page: Page, language: 'de' | 'en' = 'de') {
  const t = SECURITY_TAB[language]
  await expect(page.getByRole('region', { name: t.twofa, exact: true }).getByText(t.twofaChip)).toBeVisible()
  await expect(page.getByRole('region', { name: t.passkeys, exact: true }).locator('.cl-set-row').first()).toBeVisible()
}

/** Signs out through the visible button and waits for the sign-in page. */
export async function signOut(page: Page, language: 'de' | 'en' = 'de') {
  await page.getByRole('button', { name: language === 'de' ? 'Abmelden' : 'Sign out' }).click()
  await expect(page).toHaveURL(/\/login/)
}

/**
 * Runs `open` (a navigation) and returns once the page has received and drawn the answer of `GET /api<apiPath>`. Some forms are drawn at once with
 * their defaults and take the stored values when their request answers; whatever is typed or clicked before that is overwritten. A test that acts on
 * such a form waits for the answer first (the appearance of the defaults proves nothing: the stored value may equal them).
 */
export async function loadedAfter(page: Page, apiPath: string, open: () => Promise<unknown>): Promise<void> {
  const answered = page.waitForResponse((r) => r.request().method() === 'GET' && new URL(r.url()).pathname === `/api${apiPath}`)
  await open()
  await (await answered).finished()
  // the page draws the answer within a frame or two of receiving it
  await page.evaluate(() => new Promise<void>((done) => requestAnimationFrame(() => requestAnimationFrame(() => done()))))
}
