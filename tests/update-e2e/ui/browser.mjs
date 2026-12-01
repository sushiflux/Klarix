// The browser of the UI scripts (update-ui.mjs, rollback-ui.mjs): the same two modes as the main end-to-end suite (tests/e2e, see its README).
//   visible  (default on a Windows desktop with a second monitor) ONE real Chromium window on that monitor; it never takes the focus, and a guard
//            watches the foreground window and ends the script when the script would change it (scripts/visible/visible.ts).
//   headless the Playwright container klarix-upd-e2e-pw on 127.0.0.1:5328 (CI, Linux, one monitor, or E2E_HEADLESS=1).
// E2E_VISIBLE=1 insists on visible and refuses to start where that is not safe; E2E_SLOWMO=<ms> slows the visible browser down.
// Both modes reach the app as host.docker.internal:5323 (the visible Chromium maps the name to 127.0.0.1 itself). The visible mode shares its state folder
// (tests/e2e/.run/visible) with the main suite and takes the same lock (.run/visible.lock): a second visible run waits for the first and never opens a second window.
import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync } from 'node:fs'
import { createServer } from 'node:net'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createRequire } from 'node:module'

const here = dirname(fileURLToPath(import.meta.url))
const e2e = resolve(here, '..', '..', 'e2e')
const { chromium } = createRequire(join(e2e, 'package.json'))('playwright-core')
const visible = await import(new URL(`file:///${join(e2e, 'scripts', 'visible', 'visible.ts').replace(/\\/g, '/')}`).href)

const MAX_AGE_MS = 5_000

/**
 * E2E_SYSTEM_CHROME=1: runs the visible window with the installed Google Chrome instead of the Chromium that Playwright downloaded. For a machine where
 * that download does not start (Windows reports an invalid side-by-side configuration for its chrome.exe). A folder with the layout Playwright expects is
 * made whose chrome-win64 is a junction to the Chrome installation: nothing is copied into or changed in the installation. Remove the junction with
 * `cmd /c rmdir <junction>` (never a recursive delete: that would follow it).
 */
function useSystemChrome() {
  const chrome = process.env.E2E_SYSTEM_CHROME_DIR || 'C:\\Program Files\\Google\\Chrome\\Application'
  if (!existsSync(join(chrome, 'chrome.exe'))) throw new Error(`E2E_SYSTEM_CHROME=1 but there is no chrome.exe in ${chrome}`)
  const wanted = execFileSync(process.execPath, ['-e', "console.log(require('playwright-core').chromium.executablePath())"], { cwd: e2e, encoding: 'utf8' }).trim()
  // <browsers>/chromium-<n>/chrome-win64/chrome.exe: the folder chrome-win64 becomes the junction
  const link = dirname(wanted)
  const browsers = process.env.E2E_BROWSERS_DIR || join(process.env.TEMP || process.env.TMP || '.', 'klarix-upd-e2e-browsers')
  const target = join(browsers, link.slice(link.indexOf('chromium-')))
  if (!existsSync(join(target, 'chrome.exe'))) {
    mkdirSync(dirname(target), { recursive: true })
    execFileSync('cmd.exe', ['/c', 'mklink', '/J', target, chrome], { stdio: 'ignore' })
  }
  process.env.PLAYWRIGHT_BROWSERS_PATH = browsers
  console.log(`[ui] using the installed Google Chrome (${chrome}) through a junction in ${browsers}`)
}

async function freePort() {
  return await new Promise((resolvePort, reject) => {
    const server = createServer()
    server.once('error', reject)
    server.listen(0, '127.0.0.1', () => {
      const { port } = server.address()
      server.close(() => resolvePort(port))
    })
  })
}

/**
 * Opens the browser. Returns { browser, baseURL, assertFocus(label), finish() }: call assertFocus at checkpoints (it throws when the run changed the
 * foreground), and finish() after browser.close() (stops the visible browser and the guard, prints what the guard saw, returns true when the script
 * must count as failed).
 */
export async function openBrowser({ viewport = { width: 1280, height: 900 }, containerEndpoint = 'ws://127.0.0.1:5328/upd', baseURL = 'http://host.docker.internal:5323' } = {}) {
  const mode = visible.chooseMode()
  if (!mode.visible) {
    console.log(`[ui] browser: headless in the Playwright container (${mode.reason})`)
    return { browser: await chromium.connect(containerEndpoint), baseURL, assertFocus() {}, async finish() { return false } }
  }

  if (process.env.E2E_SYSTEM_CHROME === '1') useSystemChrome()
  console.log(`[ui] browser: visible (Chromium on ${mode.monitor.device})`)
  if (!visible.chromiumInstalled()) visible.installChromium((m) => console.log(`[ui] ${m}`))
  const layout = visible.planLayout(mode.monitor, viewport)
  const session = await visible.start({ monitor: mode.monitor, port: await freePort(), layout, stackPids: () => [], log: (m) => console.log(`[ui] ${m}`) })
  // The script opens one context with one page: one window, which closes with the script. (The browser itself is the one of scripts/visible/server.ts.)
  const browser = await chromium.connect(session.wsEndpoint, { slowMo: Number(process.env.E2E_SLOWMO || 0) })
  // The script's first page opens the window: from then on the guard must have confirmed it as unactivatable without taskbar button, before any step
  // runs (otherwise the script is stopped through the stop file and fails). A script that never opens a page has no window and nothing to prove.
  let windowExpected = false
  const newContext = browser.newContext.bind(browser)
  browser.newContext = async (...args) => {
    const context = await newContext(...args)
    const newPage = context.newPage.bind(context)
    context.newPage = async (...pageArgs) => {
      const page = await newPage(...pageArgs)
      windowExpected = true
      await visible.requireProtectedWindow()
      return page
    }
    return context
  }

  let violation = null
  const problem = () => {
    const state = visible.readGuard()
    return visible.unsafeReason(state, windowExpected, MAX_AGE_MS)
  }
  // The run is ended at once when the guard reports that the foreground changed because of it
  const watch = setInterval(() => {
    const reason = problem()
    if (!reason || violation) return
    violation = reason
    console.error(`[ui] STOP: ${reason}`)
    void visible.stop(session).finally(() => process.exit(3))
  }, 200)

  return {
    browser,
    baseURL,
    assertFocus(label) {
      const reason = problem()
      if (reason) throw new Error(`Focus guard (${label}): ${reason}`)
    },
    async finish() {
      clearInterval(watch)
      const last = await visible.stop(session)
      if (!last) return false
      console.log(`[ui] foreground guard: ${last.ownChanges} foreground changes caused by the script, ${Math.max(0, last.changes - 1 - last.ownChanges)} by other programs; ${last.protectedFrames} of ${last.frames} browser window(s) confirmed unactivatable without taskbar button, ${last.firstSightOnPrimary} first seen on the primary monitor`)
      // one window, confirmed unactivatable without taskbar button: a script that opened a page and ends without that has failed
      const windowProblem = windowExpected && (last.frames !== 1 || last.protectedFrames < 1)
      if (windowProblem) console.error(`[ui] FAILED: ${last.frames} browser window(s) opened, ${last.protectedFrames} confirmed unactivatable without taskbar button (must be 1 and 1)`)
      return Boolean(violation || visible.describeViolation(last) || windowProblem)
    },
  }
}

/**
 * Keeps the page from writing the real clipboard of the person at the machine. The app copies through `document.execCommand('copy')` (plain http) or
 * `navigator.clipboard.writeText`; both are replaced by functions that only record the text in `window.__copied` (read it with `page.evaluate`).
 * Call once on the context before the first page opens.
 */
export async function stubClipboard(context) {
  await context.addInitScript(() => {
    window.__copied = null
    const original = document.execCommand.bind(document)
    document.execCommand = (command, ...rest) => {
      if (String(command).toLowerCase() !== 'copy') return original(command, ...rest)
      const active = document.activeElement
      const selected = active && 'value' in active && typeof active.selectionStart === 'number' ? String(active.value).slice(active.selectionStart, active.selectionEnd) : String(document.getSelection() ?? '')
      window.__copied = selected
      return true
    }
    try { Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async (text) => { window.__copied = String(text) } } }) } catch { /* not replaceable here */ }
  })
}
