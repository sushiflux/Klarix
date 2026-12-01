// The test base of the suite: every test gets its own client address (own rate-limit bucket), a guard that fails on browser dialogs
// and on uncaught page errors, and helpers to create users and to sign a browser session in without the UI.
import { test as base, expect, type BrowserContext, type Page } from '@playwright/test'
import { ADMIN, BROWSER_URL, VISIBLE } from '../scripts/config.ts'
import { requireProtectedWindow } from '../scripts/visible/visible.ts'
import { assertFocusUntouched } from './focus.ts'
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
  /** Visible mode only: before and after every test, the foreground must be untouched by the run (see support/focus.ts). */
  focusGuard: void
}

/** Every screen key of the live helper (ScreenHints.screen): all marked as seen so that no tour covers a test. */
export const HELPER_SCREENS = ['account', 'accounts', 'admin', 'anomalies', 'bank-setup', 'budget', 'categories', 'countdown', 'dashboard', 'debts', 'goals', 'transactions']

let userCounter = 0

const plain = base.extend<Fixtures>({
  helperSeen: [true, { option: true }],
  allowPageErrors: [false, { option: true }],

  focusGuard: [
    async ({}, use) => {
      assertFocusUntouched('before the test')
      await use()
      assertFocusUntouched('after the test')
    },
    { auto: true },
  ],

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

// ── Visible mode: one shared browser context and page ───────────────────────────────────────────────────────────────

/**
 * In the visible mode (scripts/visible/visible.ts) every test of every worker runs in ONE browser context and ONE window: Playwright resets the context
 * between tests ("context reuse": cookies, storage, routes, init scripts, clock, viewport, colour scheme, motion preference). What it cannot reset is
 * decided by the context's creation options, and a different value there would mean a NEW context, which is a new window. Two such options differ
 * between the specs: the language and the base URL. The base URL is the same in every visible spec (the specs on another origin run in the container,
 * see playwright.config.ts). The language is taken out of the creation options and applied to the page of each test through the DevTools protocol, with
 * the same two commands Playwright itself uses for a context locale; detaching the session at the end of the test takes the override away again.
 */
const withoutLocale = plain.extend({
  // Internal Playwright fixture (the creation options of the context), pinned by the version of @playwright/test: the locale is not part of it here.
  _combinedContextOptions: [
    async ({ _combinedContextOptions }: { _combinedContextOptions: Record<string, unknown> }, use: (value: Record<string, unknown>) => Promise<void>) => {
      const { locale: _locale, ...rest } = _combinedContextOptions
      await use(rest)
    },
    { scope: 'test', box: true },
  ] as never,
} as never)

const visibleExtension = withoutLocale.extend<{ visibleEmulation: void }>({
  visibleEmulation: [
    async ({ page, context, locale }, use) => {
      // The window of the page exists now: no step of this test runs before the guard has confirmed it as unactivatable and without taskbar button
      // (otherwise the run is stopped through the stop file and this test fails with the reason)
      await requireProtectedWindow()
      // Never touch the real clipboard of the person at the machine: a visible run must not write it. Specs that copy are tagged @headless and run
      // in the container; one that is not tagged fails here with the reason instead of overwriting the clipboard.
      await context.addInitScript(() => {
        const refuse = () => {
          throw new Error('The real clipboard is off limits in a visible run: tag this spec @headless (it runs in the container).')
        }
        document.execCommand = new Proxy(document.execCommand, {
          apply(target, thisArg, args: [string, ...unknown[]]) {
            if (/^(copy|cut)$/i.test(args[0])) return refuse()
            return Reflect.apply(target, thisArg, args)
          },
        })
        if (navigator.clipboard) {
          navigator.clipboard.writeText = () => Promise.reject(new Error('The real clipboard is off limits in a visible run: tag this spec @headless.'))
          navigator.clipboard.write = navigator.clipboard.writeText as never
        }
      })
      const session = await context.newCDPSession(page)
      await session.send('Emulation.setLocaleOverride', { locale })
      const userAgent = await page.evaluate(() => navigator.userAgent)
      await session.send('Emulation.setUserAgentOverride', { userAgent, acceptLanguage: locale })
      await use()
      await session.detach().catch(() => {})
    },
    { auto: true },
  ],
})

export const test: typeof plain = VISIBLE ? (visibleExtension as unknown as typeof plain) : plain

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
