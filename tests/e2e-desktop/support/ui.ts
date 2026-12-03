// Steps of the program's UI shared by the specs (German UI; roles and labels only).
import { expect, type Page } from '@playwright/test'

export interface Credentials {
  username: string
  password: string
}

/** The first-account form of a fresh data folder: no setup code field; creates the administrator and signs in. */
export async function createFirstAccount(page: Page, who: Credentials) {
  await expect(page.getByRole('heading', { name: 'Willkommen bei Klarix' })).toBeVisible()
  await page.getByLabel('Benutzername').fill(who.username)
  await page.getByLabel('Passwort', { exact: true }).fill(who.password)
  await page.getByLabel('Passwort wiederholen').fill(who.password)
  await page.getByRole('button', { name: 'Einrichten und anmelden' }).click()
  await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
}

/** The sign-in form. */
export async function signIn(page: Page, who: Credentials) {
  await expect(page.getByRole('heading', { name: 'Willkommen zurück' })).toBeVisible()
  await page.getByLabel('Benutzername').fill(who.username)
  await page.getByLabel('Passwort', { exact: true }).fill(who.password)
  await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
}

export async function signOut(page: Page) {
  await page.getByRole('button', { name: 'Abmelden' }).click()
  await expect(page.getByRole('heading', { name: 'Willkommen zurück' })).toBeVisible()
}

/** The window buttons of the title bar. */
export function windowButton(page: Page, which: 'minimize' | 'maximize' | 'close') {
  return page.locator(`.cl-winctl [data-win="${which}"]`)
}
