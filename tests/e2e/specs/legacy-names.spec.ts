// Transitions from the previous product name: a browser that still holds the old storage keys or the old refresh cookie
// must keep working and end up with the new names.
import { LegacyRefreshCookieName, LegacyStoragePrefix, LegacyTokenKey, LegacyUserKey } from '../support/legacy.ts'
import { expect, test } from '../support/test.ts'

const html = (page: import('@playwright/test').Page, attribute: string) => page.evaluate((a) => document.documentElement.getAttribute(a), attribute)

test.describe('old browser state of the previous name', () => {
  // The helper "seen" mark is written by the old name in this test; the fixture must not pre-fill the new one
  test.use({ helperSeen: false })

  test('old storage keys are moved to the new names once; the user keeps theme, design and language', async ({ page, api, newUser }) => {
    const user = await newUser()
    const session = await api.login(user.username, user.password)
    const { token, ...profile } = session.data
    const helperSeen = JSON.stringify({ intro: true, screens: ['dashboard'] })

    // State of an old installation, written once before the app loads (not by an init script, which would write it again on every load)
    await page.goto('/api/health')
    await page.evaluate(
      ([prefix, t, u, seen]) => {
        localStorage.setItem(`${prefix}token`, t)
        localStorage.setItem(`${prefix}user`, u)
        localStorage.setItem(`${prefix}theme`, 'dark')
        localStorage.setItem(`${prefix}design`, 'leicht')
        localStorage.setItem(`${prefix}lang`, 'en')
        localStorage.setItem(`${prefix}helper_seen`, seen)
        sessionStorage.setItem(`${prefix}draft`, 'kept')
      },
      [LegacyStoragePrefix, token, JSON.stringify(profile), helperSeen] as const,
    )

    await page.goto('/')
    await expect(page).not.toHaveURL(/\/login/)
    await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible()

    // the user's choices came along
    expect(await html(page, 'data-theme')).toBe('dark')
    expect(await html(page, 'data-design')).toBe('leicht')
    const stored = await page.evaluate(() => ({
      theme: localStorage.getItem('klarix_theme'),
      design: localStorage.getItem('klarix_design'),
      lang: localStorage.getItem('klarix_lang'),
      helper: localStorage.getItem('klarix_helper_seen'),
      draft: sessionStorage.getItem('klarix_draft'),
    }))
    expect(stored).toEqual({ theme: 'dark', design: 'leicht', lang: 'en', helper: helperSeen, draft: 'kept' })

    // the old keys are gone from both storages (the session lives on under the new token key)
    const leftovers = await page.evaluate((prefix) => [...Object.keys(localStorage), ...Object.keys(sessionStorage)].filter((k) => k.startsWith(prefix)), LegacyStoragePrefix)
    expect(leftovers, `${LegacyTokenKey} and ${LegacyUserKey} included`).toEqual([])
    expect(await page.evaluate(() => localStorage.getItem('klarix_token'))).toBeTruthy()

    // a second load changes nothing
    await page.reload()
    await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible()
    expect(await html(page, 'data-theme')).toBe('dark')
    expect(await page.evaluate(() => localStorage.getItem('klarix_lang'))).toBe('en')
  })

  test('a browser with an expired old token and the old refresh cookie is signed in silently and then holds the new cookie', async ({ page, context, api, newUser, baseURL }) => {
    const user = await newUser()
    const session = await api.login(user.username, user.password)
    expect(session.refreshCookie).toBeTruthy()
    const host = new URL(baseURL!).hostname
    // State of an old installation after the 15 minutes of the access token: the old keys hold a useless token and the profile, and the only
    // valid credential is the cookie of the previous name. (The app restores a session from storage; with no stored user it shows the sign-in page, as before the rename.)
    const { token, ...profile } = session.data
    void token
    await context.addCookies([{ name: LegacyRefreshCookieName, value: session.refreshCookie!, domain: host, path: '/api/auth', httpOnly: true, sameSite: 'Strict' }])
    await page.goto('/api/health')
    await page.evaluate(
      ([prefix, u]) => {
        localStorage.setItem(`${prefix}token`, 'abgelaufen')
        localStorage.setItem(`${prefix}user`, u)
      },
      [LegacyStoragePrefix, JSON.stringify(profile)] as const,
    )

    await page.goto('/profile')
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(new URL(page.url()).pathname).toBe('/profile')
    expect(await page.evaluate(() => localStorage.getItem('klarix_token'))).toBeTruthy()

    // the rotation set the new cookie and expired the old one
    await expect
      .poll(async () => (await context.cookies()).map((c) => c.name).sort())
      .toEqual(['klarix_refresh'])
    const cookie = (await context.cookies()).find((c) => c.name === 'klarix_refresh')!
    expect(cookie.httpOnly).toBe(true)
    expect(cookie.value).not.toBe(session.refreshCookie)

    // and it keeps working with the new cookie alone
    await page.evaluate(() => localStorage.setItem('klarix_token', 'abgelaufen'))
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
  })
})
