import { defineConfig, type PlaywrightTestConfig } from '@playwright/test'
import { BROWSER_SECURE_URL, BROWSER_URL, PW_WS_ENDPOINT } from './scripts/config.ts'

// Two phases, run one after the other by scripts/run.ts (npm test):
//   main      "setup" (first administrator) and "chromium" (everything that is independent of the others, in parallel)
//   instance  tests that change instance-wide settings (maintenance mode, module switches, ...): alone, one worker, in file order
// They are separate runs, not project dependencies, because Playwright skips dependent projects when a project before them has a failing test;
// a red test in "main" must never hide the "instance" tests. Select the phase with E2E_PHASE=instance (default: main).
const phase = process.env.E2E_PHASE === 'instance' ? 'instance' : 'main'

const projects: PlaywrightTestConfig['projects'] =
  phase === 'instance'
    ? [{ name: 'instance', testMatch: /.*\.global\.spec\.ts/, fullyParallel: false }]
    : [
        // The first administrator through the one-time setup code (the rest of the suite signs in with that account)
        { name: 'setup', testMatch: /.*\.setup\.ts/ },
        // Every test works with its own user and its own client address
        { name: 'chromium', dependencies: ['setup'], testMatch: /.*\.spec\.ts/, testIgnore: /.*\.(global|secure)\.spec\.ts/ },
        // Specs that need a secure context (WebAuthn): the same app under localhost, which browsers trust over plain http (see scripts/config.ts)
        { name: 'secure', dependencies: ['setup'], testMatch: /.*\.secure\.spec\.ts/, use: { baseURL: BROWSER_SECURE_URL } },
      ]

// The browser runs in the official Playwright Docker image (started by scripts/stack.ts, "npm test" does it for you) and is reached over
// its websocket; the tests themselves run here. Browser and Node reach the app through different addresses (see scripts/config.ts).
export default defineConfig({
  testDir: './specs',
  outputDir: `./.run/test-results-${phase}`,
  timeout: 45_000,
  expect: { timeout: 8_000 },
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  // A flaky test is a bug: no retries that would hide it
  retries: 0,
  workers: phase === 'instance' ? 1 : process.env.E2E_WORKERS ? Number(process.env.E2E_WORKERS) : 4,
  reporter: [['list'], ['html', { open: 'never', outputFolder: `.run/report-${phase}` }], ['json', { outputFile: `.run/results-${phase}.json` }]],
  // The reports are uploaded as a public CI artifact; on CI Playwright would write the last commit (author, e-mail, message) and its diff
  // into them. They are not needed there.
  captureGitInfo: { commit: false, diff: false },
  use: {
    baseURL: BROWSER_URL,
    connectOptions: { wsEndpoint: PW_WS_ENDPOINT, timeout: 30_000 },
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
