import { defineConfig, type PlaywrightTestConfig } from '@playwright/test'
import { BROWSER_SECURE_URL, BROWSER_URL, HOST_MAP_ARG, PW_WS_ENDPOINT, SLOW_MO, VISIBLE } from './scripts/config.ts'

// Phases, run one after the other by scripts/run.ts (npm test):
//   main      "setup" (first administrator) and "chromium" (everything that is independent of the others, in parallel)
//   instance  tests that change instance-wide settings (maintenance mode, module switches, ...): alone, one worker, in file order
//   headless  only in the visible mode (see below): the specs that must not run in the one visible window
// They are separate runs, not project dependencies, because Playwright skips dependent projects when a project before them has a failing test;
// a red test in "main" must never hide the "instance" tests. Select the phase with E2E_PHASE=instance|headless (default: main).
const phase = process.env.E2E_PHASE === 'instance' ? 'instance' : process.env.E2E_PHASE === 'headless' ? 'headless' : 'main'

// Visible mode (E2E_VISIBLE=1, set by scripts/run.ts on a Windows desktop with a second monitor): ONE browser window for the whole run. The workers
// reuse one browser context and one page (Playwright's context reuse, reset between tests), one worker at a time. What cannot share that window
// runs in the headless browser in the "headless" phase of the same run: specs tagged @headless (they write the real clipboard, or need another origin than
// the one the shared context has) and the project "secure" (WebAuthn needs the origin localhost). Without the visible mode nothing is split.
const visible = process.env.E2E_VISIBLE === '1'
const split = visible || phase === 'headless'
const HEADLESS_TAG = /@headless/
const needsSetup = process.env.E2E_HEADLESS_SETUP === '1'
const dependsOnSetup = needsSetup ? { dependencies: ['setup'] } : {}

const projects: PlaywrightTestConfig['projects'] =
  phase === 'instance'
    ? [{ name: 'instance', testMatch: /.*.global.spec.ts/, fullyParallel: false }]
    : phase === 'headless'
      ? [
          // The first administrator already exists (the visible phase created it): no setup here, unless that phase ran nothing (E2E_HEADLESS_SETUP)
          ...(needsSetup ? [{ name: 'setup', testMatch: /.*.setup.ts/ }] : []),
          { name: 'chromium', ...dependsOnSetup, testMatch: /.*.spec.ts/, testIgnore: /.*.(global|secure).spec.ts/, grep: HEADLESS_TAG },
          { name: 'secure', ...dependsOnSetup, testMatch: /.*.secure.spec.ts/, use: { baseURL: BROWSER_SECURE_URL } },
        ]
      : [
          // The first administrator through the one-time setup code (the rest of the suite signs in with that account)
          { name: 'setup', testMatch: /.*.setup.ts/ },
          // Every test works with its own user and its own client address
          { name: 'chromium', dependencies: ['setup'], testMatch: /.*.spec.ts/, testIgnore: /.*.(global|secure).spec.ts/, ...(split ? { grepInvert: HEADLESS_TAG } : {}) },
          // Specs that need a secure context (WebAuthn): the same app under localhost, which browsers trust over plain http (see scripts/config.ts)
          ...(visible ? [] : [{ name: 'secure', dependencies: ['setup'], testMatch: /.*.secure.spec.ts/, use: { baseURL: BROWSER_SECURE_URL } }]),
        ]

// The "instance" phase runs the same way in visible mode, apart from the grep: its specs are never tagged.
// The browser is Playwright's Chromium on this machine, headless (scripts/browser.ts, started by scripts/stack.ts; "npm test" does it for you) and
// reached over its websocket; the tests themselves run here. Browser and Node reach the app through different addresses (see scripts/config.ts).
// Visible mode (E2E_VISIBLE=1, set by scripts/run.ts on a Windows desktop with a second monitor): the same, but the server is a Playwright server on the
// host and the browser is a real window on the secondary monitor (scripts/visible/visible.ts). Same tests, same viewport, same locale.
export default defineConfig({
  testDir: './specs',
  outputDir: `./.run/test-results-${phase}`,
  timeout: 45_000,
  expect: { timeout: 8_000 },
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  // A flaky test is a bug: no retries that would hide it
  retries: 0,
  // One worker in the visible mode: the tests take turns in the one window
  workers: visible || phase === 'instance' ? 1 : process.env.E2E_WORKERS ? Number(process.env.E2E_WORKERS) : 4,
  reporter: [['list'], ['html', { open: 'never', outputFolder: `.run/report-${phase}` }], ['json', { outputFile: `.run/results-${phase}.json` }]],
  // The reports are uploaded as a public CI artifact; on CI Playwright would write the last commit (author, e-mail, message) and its diff
  // into them. They are not needed there.
  captureGitInfo: { commit: false, diff: false },
  use: {
    baseURL: BROWSER_URL,
    // The headless browser (scripts/browser.ts, "playwright run-server") starts with these launch options, sent by the client; the visible browser gets
    // the same argument from its own server (scripts/visible/visible.ts)
    launchOptions: { args: [HOST_MAP_ARG] },
    // slowMo: a pause after every action, so a person can follow the steps (visible mode only; the browser of the visible mode is shared, so it is a
    // property of the connection)
    connectOptions: { wsEndpoint: PW_WS_ENDPOINT, timeout: 30_000, ...(VISIBLE && SLOW_MO > 0 ? { slowMo: SLOW_MO } : {}) },
    // reuseContext: Playwright resets the one context between tests instead of creating a new one (a new context would be a new window); the browser,
    // its context and its page live in the Playwright server of scripts/visible/server.ts, so even a restarted worker finds the same window
    ...(VISIBLE ? { headless: false, reuseContext: true } : {}),
    // First start of the app: the language follows the browser, so German is the default and English tests override the locale
    locale: 'de-DE',
    timezoneId: 'Europe/Berlin',
    colorScheme: 'light',
    viewport: { width: 1280, height: 900 },
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
  },
  projects,
})
