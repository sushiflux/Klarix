// The frame of every spec: a fresh program per spec file (own temporary data folder), the specs of the file run one after the other on it, and
// every step is guarded against the program taking the focus. House rules checked after every test: no native dialog, no uncaught page error.
import { expect, test, type Page } from '@playwright/test'
import { Program, newDataDir, removeDir, type StartOptions } from './program.ts'
import { guarded } from './watcher.ts'

export { expect }

export interface Suite {
  /** The running program (the current one: `restart` replaces it). */
  readonly program: Program
  readonly page: Page
  /** The data folder of the spec; it outlives restarts and is removed after the last test. */
  readonly dataDir: string
  /** Starts the program again on the same data folder (the old one must have ended). */
  restart(): Promise<Program>
}

/** One test step with the foreground guard around it. */
export async function step<T>(name: string, fn: () => Promise<T>): Promise<T> {
  return await test.step(name, () => guarded(name, fn))
}

/**
 * Call inside `test.describe.serial(...)`. Starts the program before the first test and removes it with its data folder after the last one.
 * `launch: false` starts nothing (the spec starts programs itself, e.g. `--smoke`).
 */
export function useProgram(options: { launch?: boolean; start?: Omit<StartOptions, 'dataDir'> } = {}): Suite {
  let current: Program | undefined
  let dialogs: string[] = []
  let pageErrors: string[] = []
  // Created in beforeAll, not while the file is read: Playwright reads every spec file in the runner process and in the worker
  let dataDir = ''

  const attach = (program: Program) => {
    program.page.on('dialog', (dialog) => {
      dialogs.push(`${dialog.type()}: ${dialog.message()}`)
      void dialog.dismiss().catch(() => {})
    })
    program.page.on('pageerror', (error) => pageErrors.push(error.stack ?? error.message))
  }

  test.beforeAll(async () => {
    dataDir = newDataDir()
    if (options.launch === false) return
    current = await step('start the program', () => Program.launch({ ...options.start, dataDir }))
    attach(current)
  })

  test.beforeEach(() => {
    dialogs = []
    pageErrors = []
  })

  test.afterEach(async ({}, testInfo) => {
    // A failed test keeps a picture of the window and its layout (the program has no browser UI to look at)
    if (testInfo.status !== testInfo.expectedStatus && current?.running) {
      await testInfo.attach('window.png', { body: await current.page.screenshot({ timeout: 5000 }).catch(() => Buffer.from('')), contentType: 'image/png' })
      const layout = await current.page.evaluate(() => ({ url: location.href, inner: [innerWidth, innerHeight], topbar: document.querySelector('.cl-topbar')?.getBoundingClientRect().toJSON() ?? null })).catch(() => null)
      await testInfo.attach('layout.json', { body: JSON.stringify(layout, null, 1), contentType: 'application/json' })
    }
    // House rule: no window.confirm / alert / prompt (the program has its own dialogs); the page must not throw
    expect(dialogs, 'the program showed a native dialog (window.confirm/alert/prompt)').toEqual([])
    expect(pageErrors, 'uncaught error in the page').toEqual([])
  })

  test.afterAll(async () => {
    await current?.kill()
    if (dataDir) removeDir(dataDir)
  })

  return {
    get dataDir() {
      return dataDir
    },
    get program() {
      if (!current) throw new Error('no program is running')
      return current
    },
    get page() {
      return this.program.page
    },
    async restart() {
      if (current?.running) throw new Error('the program still runs: end it before the restart')
      await current?.disconnect()
      current = await step('start the program again', () => Program.launch({ ...options.start, dataDir }))
      attach(current)
      return current
    },
  }
}
