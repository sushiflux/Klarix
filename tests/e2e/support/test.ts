// The test base of the suite: every test gets its own client address (own rate-limit bucket), a guard that fails on browser dialogs
// and on uncaught page errors, and helpers to create users and to sign a browser session in without the UI.
import { test as base, expect, type BrowserContext, type Page } from '@playwright/test'
import { ADMIN, BROWSER_URL } from '../scripts/config.ts'
import { ApiClient, USER_PASSWORD, createUser, nextClientIp, type NewUser, type Session } from './api.ts'

export { expect }

export interface TestUser {
  username: string
  password: string
  displayName: string
  userId: number
}

interface Fixtures {
  /** Client address of this test (rate-limit bucket); the proxy turns it into X-Forwarded-For. */
  clientIp: string
  /** An API client of this test (not signed in yet). */
  api: ApiClient
  /** Creates a fresh user through the admin API (own name per test, no sharing). */
  newUser: (options?: Partial<NewUser>) => Promise<TestUser>
  /** Signs a browser session in through the API (token and refresh cookie), without the sign-in page. Returns the API client of that user. */
  signIn: (user: { username: string; password: string }, path?: string) => Promise<{ api: ApiClient; session: Session }>
  /** Convenience: a new user, signed in, on the given page. */
  asNewUser: (options?: Partial<NewUser> & { path?: string }) => Promise<{ user: TestUser; api: ApiClient }>
  /** Signs the first administrator in. */
  asAdmin: (path?: string) => Promise<{ api: ApiClient }>
  /** Pre-marks the live helper as seen so that its tour never covers a test (the helper spec turns this off). */
  helperSeen: boolean
  /** Opt-out for the one test that makes the app crash on purpose. */
  allowPageErrors: boolean
}

/** Every screen key of the live helper (ScreenHints.screen): all marked as seen so that no tour covers a test. */
export const HELPER_SCREENS = ['account', 'accounts', 'admin', 'anomalies', 'bank-setup', 'budget', 'categories', 'countdown', 'dashboard', 'debts', 'goals', 'transactions']

let userCounter = 0

export const test = base.extend<Fixtures>({
  helperSeen: [true, { option: true }],
  allowPageErrors: [false, { option: true }],

  clientIp: async ({}, use, testInfo) => {
    await use(nextClientIp(testInfo.parallelIndex))
  },

  api: async ({ clientIp }, use) => {
    await use(new ApiClient(clientIp))
  },

  context: async ({ context, clientIp, helperSeen, allowPageErrors }, use) => {
    await context.setExtraHTTPHeaders({ 'x-e2e-client-ip': clientIp })
    if (helperSeen) {
      await context.addInitScript((screens) => {
        try {
          if (!localStorage.getItem('klarix_helper_seen')) localStorage.setItem('klarix_helper_seen', JSON.stringify({ intro: true, screens }))
        } catch {
          /* documents without storage (about:blank) */
        }
      }, HELPER_SCREENS)
    }
    // House rule: no window.confirm / alert / prompt anywhere. The guard fails the test, whatever it was doing.
    const dialogs: string[] = []
    context.on('dialog', (dialog) => {
      dialogs.push(`${dialog.type()}: ${dialog.message()}`)
      void dialog.dismiss().catch(() => {})
    })
    const pageErrors: string[] = []
    context.on('weberror', (error) => pageErrors.push(error.error().stack ?? error.error().message))

    await use(context)

    expect(dialogs, 'the browser showed a native dialog (window.confirm/alert/prompt); the app must use its own dialogs').toEqual([])
    if (!allowPageErrors) expect(pageErrors, 'uncaught error in the page').toEqual([])
  },

  newUser: async ({}, use, testInfo) => {
    await use(async (options = {}) => {
      userCounter += 1
      const username = options.username ?? `u${testInfo.parallelIndex}x${userCounter}x${Date.now().toString(36).slice(-4)}`
      const created = await createUser(testInfo.parallelIndex, {
        username,
        password: options.password ?? USER_PASSWORD,
        displayName: options.displayName,
        role: options.role,
        mustChangePassword: options.mustChangePassword,
      })
      return { username, password: options.password ?? USER_PASSWORD, displayName: options.displayName ?? username, userId: created.id }
    })
  },

  signIn: async ({ page, context, api, baseURL }, use) => {
    await use(async (user, path = '/') => {
      const session = await api.login(user.username, user.password)
      await seedSession(page, context, session, new URL(baseURL ?? BROWSER_URL).hostname)
      await page.goto(path)
      return { api, session }
    })
  },

  asNewUser: async ({ newUser, signIn }, use) => {
    await use(async (options = {}) => {
      const { path, ...rest } = options
      const user = await newUser(rest)
      const { api } = await signIn(user, path ?? '/')
      return { user, api }
    })
  },

  asAdmin: async ({ signIn }, use) => {
    await use(async (path = '/') => {
      const { api } = await signIn(ADMIN, path)
      return { api }
    })
  },
})

/** Writes the session where the app reads it (localStorage) and the refresh cookie into the browser context. */
async function seedSession(page: Page, context: BrowserContext, session: Session, cookieHost: string) {
  if (session.refreshCookie) {
    await context.addCookies([{ name: 'klarix_refresh', value: session.refreshCookie, domain: cookieHost, path: '/api/auth', httpOnly: true, sameSite: 'Strict' }])
  }
  const { token, ...user } = session.data
  // Any same-origin document works as a place to write localStorage; the health answer is the cheapest one
  await page.goto('/api/health')
  await page.evaluate(([t, u]) => {
    localStorage.setItem('klarix_token', t)
    localStorage.setItem('klarix_user', u)
  }, [token, JSON.stringify(user)] as const)
}
