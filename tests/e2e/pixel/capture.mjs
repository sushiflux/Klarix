// Pixel harness, capture side. Runs INSIDE the Playwright container (started by run.mjs, network "none", no host ports): serves the built app
// from /dist on the container's loopback, answers every /api call from the frozen mock, and writes one PNG per state and combination
// (plus the computed-style channel and the CSS rule coverage).
//
//   node capture.mjs --dist /dist --out /sets/<name> [--dev-dist /dist-dev] [--grep <re>] [--workers 6] [--channels pixels,styles]
//                    [--coverage] [--canary <state id>] [--canary-selector <css>]
import http from 'node:http'
import fs from 'node:fs'
import path from 'node:path'
import zlib from 'node:zlib'
import crypto from 'node:crypto'
import { chromium } from 'playwright'
import { mockApi } from './mock/demo-data.mjs'
import { mockExtensions } from './mock/extensions.mjs'
import { NOW, parseCombo, selectStates } from './catalog.mjs'
import { recordStyles } from './styles.mjs'

const args = parseArgs(process.argv.slice(2))
const DIST = args.dist
const DEV_DIST = args['dev-dist'] || null
const OUT = args.out
const WORKERS = Number(args.workers || 6)
const CHANNELS = (args.channels || 'pixels,styles').split(',')
const COVERAGE = !!args.coverage
const CANARY = args.canary || null
const CANARY_SELECTOR = args['canary-selector'] || 'h1, .cl-page-title, .cl-dialog-title, .cl-modal-title, .cl-login-box h1, h2'
const MAX_HEIGHT = 16000

function parseArgs(list) {
  const o = {}
  for (let i = 0; i < list.length; i++) {
    const a = list[i]
    if (!a.startsWith('--')) continue
    const k = a.slice(2)
    const next = list[i + 1]
    if (next === undefined || next.startsWith('--')) o[k] = true
    else { o[k] = next; i++ }
  }
  return o
}

// ── static servers (container loopback only) ─────────────────────────────────────────────────────────────────────────────
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.woff2': 'font/woff2', '.woff': 'font/woff',
  '.ttf': 'font/ttf', '.json': 'application/json', '.png': 'image/png', '.ico': 'image/x-icon', '.webp': 'image/webp', '.pdf': 'application/pdf', '.md': 'text/markdown' }
function serve(root, port) {
  const server = http.createServer((req, res) => {
    const url = new URL(req.url, 'http://x')
    let file = path.join(root, decodeURIComponent(url.pathname))
    if (!file.startsWith(root) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(root, 'index.html')
    if (path.basename(file) === 'index.html') {
      // The app boots only after every declared font face is loaded: layouts that measure text once (the segmented control decides between one row and a stack)
      // otherwise depend on whether the font arrived before or after the measurement. Same injection for every dist, so pictures stay comparable.
      // images of the bundle are decoded before the app starts too: a logo that arrives after the first layout moves everything below it by a fraction of a pixel,
      // and the compositor keeps the old sub-pixel phase of the text in already rastered tiles (the same layout then comes out in two ways, by chance)
      const assetDir = path.join(root, 'assets')
      const images = fs.existsSync(assetDir) ? fs.readdirSync(assetDir).filter((f) => /\.(png|webp|jpe?g|gif|svg)$/i.test(f)).map((f) => '/assets/' + f) : []
      const html = fs.readFileSync(file, 'utf8').replace(/<script type="module" crossorigin src="([^"]+)"><\/script>/, (_m, src) =>
        `<script type="module">window.__pixelImages = await Promise.all(${JSON.stringify(images)}.map((u) => new Promise((r) => { const i = new Image(); i.onload = i.onerror = () => r(i); i.src = u })))
await Promise.all(window.__pixelImages.map((i) => i.decode().catch(() => null)))
await Promise.all([...document.fonts].map((f) => f.load().catch(() => null))); await import(${JSON.stringify(src)})</script>`)
      res.writeHead(200, { 'content-type': MIME['.html'], 'cache-control': 'no-store' })
      res.end(html)
      return
    }
    res.writeHead(200, { 'content-type': MIME[path.extname(file)] ?? 'application/octet-stream', 'cache-control': 'no-store' })
    fs.createReadStream(file).pipe(res)
  })
  return new Promise((r) => server.listen(port, '127.0.0.1', () => r(server)))
}
const servers = [await serve(DIST, 5601)]
if (DEV_DIST) servers.push(await serve(DEV_DIST, 5602))

// ── jobs ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────
const selected = selectStates(args.grep, { dev: !!DEV_DIST })
// states that need the development dist: named as skipped (the manifest and the compare report list them), never silently missing
const skipped = DEV_DIST ? [] : selectStates(args.grep, { dev: true }).filter((s) => s.devBuild).map((s) => ({ id: s.id, reason: 'needs a development dist (--dev-dist), none given' }))
const jobs = []
for (const state of selected) {
  for (const combo of state.combos) {
    if (CHANNELS.includes('pixels')) jobs.push({ state, combo: parseCombo(combo), channel: 'pixels' })
  }
  // computed styles: page and dialog states, the four looks at 1280 px, German
  if (CHANNELS.includes('styles') && state.styles) {
    for (const combo of state.combos.filter((c) => c.endsWith('-de-1280'))) jobs.push({ state, combo: parseCombo(combo), channel: 'styles' })
  }
}

fs.mkdirSync(OUT, { recursive: true })
const ALL_SEEN = ['dashboard', 'accounts', 'bank-setup', 'transactions', 'budget', 'goals', 'debts', 'categories', 'anomalies', 'countdown', 'account', 'admin', 'about']
const browser = await chromium.launch({ args: ['--font-render-hinting=none', '--disable-skia-runtime-opts', '--disable-lcd-text', '--disable-partial-raster'] })
const manifest = {
  version: 1,
  started: new Date().toISOString(),
  grep: args.grep || null,
  channels: CHANNELS,
  workers: WORKERS,
  canary: CANARY ? { state: CANARY, selector: CANARY_SELECTOR } : null,
  browser: browser.version(),
  states: selected.map((s) => ({ id: s.id, kind: s.kind, tags: s.tags, combos: s.combos })),
  skipped,
  images: {},
  styles: {},
  failures: [],
  pageErrors: {},
}
const coverage = { pixels: new Map(), styles: new Map() }

const t0 = Date.now()
let done = 0
let next = 0
async function worker() {
  while (next < jobs.length) {
    const job = jobs[next++]
    const started = Date.now()
    try {
      await runJob(job)
    } catch (e) {
      manifest.failures.push({ state: job.state.id, combo: job.combo.id, channel: job.channel, error: String(e?.message ?? e).split('\n').slice(0, 4).join(' | ') })
    }
    done++
    if (done % 25 === 0 || done === jobs.length) console.log(`[capture] ${done}/${jobs.length} (${Math.round((Date.now() - t0) / 1000)} s) last ${job.state.id}/${job.combo.id} ${Date.now() - started} ms`)
  }
}
await Promise.all(Array.from({ length: Math.min(WORKERS, jobs.length) }, worker))
await browser.close()
for (const s of servers) s.close()

// coverage: merged used ranges per stylesheet
if (COVERAGE) {
  for (const [channel, map] of Object.entries(coverage)) {
    if (!map.size) continue
    const sheets = [...map.values()].map((c) => ({ url: c.url, text: c.text, ranges: mergeRanges(c.ranges) }))
    fs.writeFileSync(path.join(OUT, `coverage-${channel}.json`), JSON.stringify({ sheets }))
  }
}
manifest.finished = new Date().toISOString()
manifest.seconds = Math.round((Date.now() - t0) / 1000)
manifest.jobs = jobs.length
fs.writeFileSync(path.join(OUT, 'manifest.json'), JSON.stringify(manifest, null, 1))
console.log(`[capture] ${jobs.length} jobs, ${Object.keys(manifest.images).length} images, ${Object.keys(manifest.styles).length} style files, ${manifest.failures.length} failures, ${manifest.seconds} s`)
if (skipped.length) console.log(`[capture] SKIPPED ${skipped.length} state(s), ${skipped[0].reason}: ${skipped.map((x) => x.id).join(', ')}`)
for (const f of manifest.failures) console.log(`[capture] FAIL ${f.state}/${f.combo} (${f.channel}): ${f.error}`)
process.exit(manifest.failures.length ? 1 : 0)

// ── one state in one combination ─────────────────────────────────────────────────────────────────────────────────────────
async function runJob({ state: declared, combo, channel }) {
  // a state can name the clock per channel: { pixels, styles } (the style channel takes seconds, longer than a look that ends by itself)
  const state = declared.clock && typeof declared.clock === 'object' ? { ...declared, clock: declared.clock[channel] } : declared
  const viewport = { width: combo.width, height: combo.height }
  const ctx = await browser.newContext({
    viewport, deviceScaleFactor: 1, colorScheme: 'light', timezoneId: 'Europe/Berlin', locale: combo.lang === 'de' ? 'de-DE' : 'en-GB',
    reducedMotion: state.motion ? 'no-preference' : 'reduce', serviceWorkers: 'block', permissions: ['clipboard-read', 'clipboard-write'],
  })
  // watchdog: a job that waits for something that never happens (an event, a frame of a stopped clock) must fail by name instead of stalling the whole run
  let timedOut = false
  const watchdog = setTimeout(() => { timedOut = true; ctx.close().catch(() => {}) }, 150000)
  const page = await ctx.newPage()
  const errors = []
  page.on('pageerror', (e) => errors.push(e.message.split('\n')[0]))
  const net = { pending: 0 }
  page.on('request', () => net.pending++)
  page.on('requestfinished', () => net.pending--)
  page.on('requestfailed', () => net.pending--)
  const covKey = channel
  try {
    if (state.clock === 'install') await page.clock.install({ time: new Date(NOW) })
    else await page.clock.setFixedTime(new Date(NOW))

    const user = { userId: 1, username: 'mia', displayName: 'Mia Berger', role: 'Administrator', mustChangePassword: false, mustSetup2FA: false, showCountdown: false, ...(state.user ?? {}) }
    const helper = state.helper ?? { intro: true, screens: ALL_SEEN }
    await page.addInitScript(([c, guest, user, helper, storage, session, stackKind]) => {
      // stack traces name bundle files and minified functions: the crash pages would change with every build, so they get a fixed text
      // the app draws a random preset colour for new categories, lenders and payment methods: a fixed generator makes the pictures repeatable
      let seed = 0x2f6e2b1
      Math.random = () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296 }
      // state.stack: 'library' = a frame inside a dependency and one of the app's own, 'none' = a stack that cannot be parsed
      // autofocus bookkeeping for settle(): the element the app focused by script (React autoFocus calls focus()) and the element that got focus last
      let lastScripted = null
      let lastFocusIn = null
      const nativeFocus = HTMLElement.prototype.focus
      HTMLElement.prototype.focus = function (...a) { lastScripted = this; return nativeFocus.apply(this, a) }
      document.addEventListener('focusin', (e) => { lastFocusIn = e.target }, true)
      window.__pxFocusState = () => ({ lastScripted, lastFocusIn })
      Error.prepareStackTrace = (err) => {
        if (stackKind === 'none') return `${err.name}: ${err.message}`
        if (stackKind === 'library') return `${err.name}: ${err.message}\n    at render (http://127.0.0.1:5602/node_modules/react-dom/client.js:10:20)\n    at Goals (http://127.0.0.1:5602/src/pages/Goals.tsx:30:4)`
        return `${err.name}: ${err.message}\n    at frozen (pixel-harness)`
      }
      const pre = 'klarix_'
      localStorage.setItem(pre + 'theme', c.theme)
      localStorage.setItem(pre + 'design', c.design)
      localStorage.setItem(pre + 'lang', c.lang)
      localStorage.setItem(pre + 'helper_seen', JSON.stringify(helper))
      if (!guest) {
        localStorage.setItem(pre + 'token', 'pixel-harness-token')
        localStorage.setItem(pre + 'user', JSON.stringify(user))
      }
      for (const [k, v] of Object.entries(storage)) localStorage.setItem(pre + k, v)
      // sessionStorage: only once per page, so a value the app takes and clears is not put back by the next navigation
      if (!sessionStorage.getItem('__pixel_seeded')) {
        for (const [k, v] of Object.entries(session)) sessionStorage.setItem(pre + k, v)
        sessionStorage.setItem('__pixel_seeded', '1')
      }
    }, [{ theme: combo.theme, design: combo.design, lang: combo.lang }, !!state.guest, user, helper, state.storage ?? {}, state.session ?? {}, state.stack ?? ''])

    await mockApi(page, combo.lang, state.mock ?? {})
    await mockExtensions(page, combo.lang, state.mock ?? {})
    if (COVERAGE) await page.coverage.startCSSCoverage({ resetOnNavigation: false })

    if (state.media) {
      const cdp = await ctx.newCDPSession(page)
      await cdp.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'light' }, { name: 'prefers-reduced-motion', value: state.motion ? 'no-preference' : 'reduce' }, ...state.media] })
    }
    const port = state.devBuild ? 5602 : 5601
    await page.goto(`http://127.0.0.1:${port}${state.url}`, { waitUntil: 'load' })
    // the app has mounted and the lazy route chunk has arrived (App.tsx PageLoading is gone): between two requests the network is idle too, so settle() alone cannot tell
    await page.waitForFunction((keep) => { const r = document.getElementById('root'); return !!r && r.childElementCount > 0 && (keep || !document.querySelector('.cl-page-loading')) }, !!state.keepPageLoading, { timeout: 20000, polling: 50 })
    await settle(page, net, state)
    if (state.ready) await page.locator(state.ready).first().waitFor({ state: 'visible', timeout: 15000 })
    const h = helpers(page, net, state, viewport)
    if (state.act) await state.act(page, h)
    if (!h.keepMouse && h.mouseMoved) await page.mouse.move(-1, -1)
    await settle(page, net, state)

    if (state.devBuild) await normaliseDevConsole(page)
    if (CANARY === state.id) await injectCanary(page)

    if (channel === 'pixels') {
      if (state.capture === 'frame') await growToContent(page, net, state, viewport)
      // 'full' pages (sign-in, auth, countdown, crash): Playwright's fullPage mode resizes the page while it photographs, and the segmented control (it measures once
      // and then stays stacked when its box was ever too narrow) then flips to its stacked form by chance. So the window is grown to the document instead, at most three
      // times (pages with a viewport-high minimum plus padding never settle), and a plain viewport picture is taken.
      if (state.capture === 'full') {
        for (let pass = 0; pass < 3; pass++) {
          const need = await page.evaluate(() => document.documentElement.scrollHeight)
          if (need <= viewport.height) break
          viewport.height = Math.min(need, MAX_HEIGHT)
          await page.setViewportSize(viewport)
          await settle(page, net, state)
          await realFrame(state)
        }
        // a focus that scrolled the document before the window grew leaves a few pixels of scroll offset behind (the fullPage mode ignored it)
        await page.evaluate(() => window.scrollTo(0, 0))
        await settle(page, net, state)
      }
      if (!state.noWiggle) {
        // history-dependent raster variants (glyphs of the icon font after an entrance animation, the glass sign-in box on fractional offsets): a one-pixel resize and back rasters every tile afresh
        await page.setViewportSize({ width: viewport.width, height: viewport.height + 1 })
        await settle(page, net, state)
        await realFrame(state)
        await page.setViewportSize(viewport)
        await settle(page, net, state)
        await realFrame(state)
      }
      const shots = [['', await stableShot(page, state)]]
      if (state.verify) await state.verify(page)
      if (state.capture === 'viewport') {
        // a dialog whose body scrolls gets a second shot with the body scrolled to its end, after the overlay thumb has faded out again
        // The scroll event comes with the next frame and the thumb shows one frame after it: wait for the event and for the thumb, then for its fade-out
        // (waiting for "no thumb" alone passes at once when the event has not fired yet, and the thumb then shows up in the picture or not, by chance)
        const scrolled = await page.evaluate(() => {
          const body = [...document.querySelectorAll('.cl-dialog-body, .cl-modal-body')].find((b) => b.scrollHeight > b.clientHeight + 1)
          if (!body) return false
          // the thumb is shown for 0.9 s only: the watching happens inside the page, frame by frame, so a slow host cannot miss it
          const shown = () => [...document.querySelectorAll('.cl-oscroll-track')].some((t) => t.getAttribute('data-visible') === 'true')
          const frame = () => new Promise((r) => requestAnimationFrame(() => r()))
          const watch = async () => {
            for (let i = 0; i < 300 && !shown(); i++) await frame()
            for (let i = 0; i < 1800 && shown(); i++) await frame()
            return true
          }
          // already at the end (an interaction scrolled the button into view): no scroll event will come, only the fade-out of the thumb is left
          if (body.scrollTop >= body.scrollHeight - body.clientHeight - 1) return watch()
          return new Promise((resolve) => {
            body.addEventListener('scroll', () => resolve(watch()), { once: true })
            body.scrollTop = body.scrollHeight
          })
        })
        if (scrolled) {
          await page.waitForFunction(() => [...document.querySelectorAll('.cl-oscroll-track')].every((t) => t.getAttribute('data-visible') !== 'true'), null, { timeout: 15000 })
          await settle(page, net, state)
          shots.push(['~end', await stableShot(page, state)])
        }
      }
      for (const [suffix, { buf, tries }] of shots) {
        const rel = `px/${state.id}/${combo.id}${suffix}.png`
        writeFile(rel, buf)
        const { width, height } = pngSize(buf)
        manifest.images[rel] = { state: state.id, combo: combo.id, w: width, h: height, sha256: sha(buf), tries, url: state.url }
      }
    } else {
      // the overlay scrollbar positions its (hidden) tracks only when something tells it to (mutation, scroll, resize): after a dialog's entrance it can hold
      // the position of the first frame. A resize event makes it measure again, so the recorded values describe the final layout.
      await page.evaluate(() => window.dispatchEvent(new Event('resize')))
      await frames(page, state)
      await frames(page, state)
      // hover and focus follow the pointer and the focus only on a real rendering frame (a stopped fake clock has none of its own)
      await realFrame(state)
      const data = await recordStyles(page, state.clock === 'install')
      const buf = zlib.gzipSync(Buffer.from(JSON.stringify(data)), { level: 9 })
      const rel = `st/${state.id}/${combo.id}.json.gz`
      writeFile(rel, buf)
      manifest.styles[rel] = { state: state.id, combo: combo.id, sha256: sha(buf), elements: data.elements.length, forced: Object.keys(data.forced).length }
    }

    if (COVERAGE) {
      for (const entry of await page.coverage.stopCSSCoverage()) {
        if (!/\/assets\/.+\.css$/.test(new URL(entry.url).pathname)) continue
        const name = new URL(entry.url).pathname
        const key = `${state.devBuild ? 'dev' : 'main'}:${name}`
        const c = coverage[covKey].get(key) ?? { url: key, text: entry.text, ranges: [] }
        for (const r of entry.ranges) c.ranges.push([r.start, r.end])
        if (c.ranges.length > 5000) c.ranges = mergeRanges(c.ranges)
        coverage[covKey].set(key, c)
      }
    }
    if (errors.length && !state.allowErrors) manifest.pageErrors[`${state.id}/${combo.id}`] = errors.slice(0, 3)
  } catch (e) {
    if (timedOut) throw new Error('job exceeded 150 s (stuck wait): ' + String(e?.message ?? e).split('\n')[0])
    throw e
  } finally {
    clearTimeout(watchdog)
    await ctx.close().catch(() => {})
  }
}

function helpers(page, net, state, viewport) {
  const h = {
    clockInstalled: state.clock === 'install',
    /** Sets the window height for the rest of the state (the pictures keep it): for states whose content must not scroll when something is clicked. */
    async windowHeight(height) { viewport.height = height; await page.setViewportSize(viewport); await settle(page, net, state); await realFrame(state) },
    keepMouse: false,
    mouseMoved: false,
    async click(locator) { await locator.click({ timeout: 15000 }); h.mouseMoved = true; await settle(page, net, state) },
    async hover(locator) { await locator.hover({ timeout: 15000 }); h.mouseMoved = true; h.keepMouse = true; await settle(page, net, state) },
    async focusVisible(locator) {
      // a key press first: Chromium then shows the keyboard focus ring for the programmatic focus as well
      await page.keyboard.press('Shift')
      await locator.focus({ timeout: 15000 })
      const ok = await locator.evaluate((el) => el.matches(':focus-visible'))
      if (!ok) throw new Error('focusVisible: element did not get :focus-visible')
      await settle(page, net, state)
    },
    async visible(p, sel) { await p.locator(sel).first().waitFor({ state: 'visible', timeout: 15000 }); await settle(page, net, state) },
  }
  return h
}

/** Waits until nothing is loading or moving: no open request, all font faces and images loaded, no running animation. */
async function settle(page, net, state) {
  const deadline = Date.now() + 20000
  for (;;) {
    if (state.pending || net.pending <= 0) {
      const quiet = await page.evaluate(async ([installed, pendingOk]) => {
        // with an installed (paused) fake clock requestAnimationFrame never fires; a message-channel turn is the real-time substitute
        const frame = () => new Promise((r) => { if (installed) { const ch = new MessageChannel(); ch.port1.onmessage = () => r(); ch.port2.postMessage(0) } else requestAnimationFrame(() => r()) })
        // every declared face is loaded explicitly (also the ones a page does not use yet), and must succeed. This is only deterministic together with the
        // browser flag --disable-partial-raster (see launch): with partial raster, loading faces after the first paint re-rasters part of the tiles, and
        // rounded corners and icon glyphs then come out in one of two anti-aliased variants by chance.
        const faces = [...document.fonts]
        await Promise.all(faces.map((f) => f.load().catch(() => null)))
        const bad = faces.filter((f) => f.status !== 'loaded').map((f) => `${f.family} ${f.weight} ${f.status}`)
        if (bad.length) throw new Error('fonts not loaded: ' + bad.join(', '))
        if (!faces.some((f) => f.family.replace(/"/g, '') === 'Inter')) throw new Error('fonts: no Inter face declared')
        // An element the app focused by script (login, dialogs with autoFocus) must really hold the focus before anything is read: the document has focus,
        // it is the active element and (inputs) it matches :focus-visible, i.e. the focus ring is there. Only while it is also the last element that got focus
        // (a state that moves focus on purpose, by click or Playwright, is not held to it). After about 5 s without it the state fails by name.
        const fstate = window.__pxFocusState?.()
        const ft = fstate?.lastScripted
        if (ft && ft === fstate.lastFocusIn && ft.isConnected && !ft.disabled) {
          const textual = /^(INPUT|TEXTAREA|SELECT)$/.test(ft.tagName) || ft.isContentEditable
          if (document.activeElement === ft && document.hasFocus() && (!textual || ft.matches(':focus-visible'))) window.__pxFocusTries = 0
          else {
            window.__pxFocusTries = (window.__pxFocusTries ?? 0) + 1
            if (window.__pxFocusTries > 200) throw new Error(`autofocus: <${ft.tagName.toLowerCase()} ${ft.className || ft.name || ''}> does not hold the focus (active ${document.activeElement?.tagName}, document focus ${document.hasFocus()})`)
            return false
          }
        }
        // a lazy chunk (page, chart library) that is still on its way shows a fallback; between two requests the network is idle, so look at the fallbacks themselves
        // every loading phase of the app shows a .cl-spinner (page chunk, chart library, data of a page, tab chunk)
        if (!pendingOk && document.querySelector('.cl-spinner, .cl-page-loading, .cl-chart--loading')) return false
        // the overlay scrollbar thumb of an area that was just scrolled (focus, click) fades out after 0.9 s: the picture is taken after that (a stopped clock never fades it)
        if (!installed && document.querySelector('.cl-oscroll-track[data-visible="true"]')) return false
        await Promise.all([...document.images].map((img) => (img.complete ? null : img.decode().catch(() => null))))
        for (let i = 0; i < 120; i++) {
          if (!document.getAnimations().some((a) => a.playState === 'running' && a.effect?.getComputedTiming().iterations !== Infinity)) break
          await frame()
        }
        await frame(); await frame()
        // the DOM itself must hold still: three identical snapshots in a row (a lazy page or a data fetch that has not started yet changes it)
        const sig = () => { const t = document.body.innerHTML; let x = 5381; for (let i = 0; i < t.length; i++) x = ((x * 33) ^ t.charCodeAt(i)) >>> 0; return t.length + ':' + x }
        let last = sig(), same = 0
        for (let i = 0; i < 200 && same < 2; i++) { await frame(); const now = sig(); if (now === last) same++; else { same = 0; last = now } }
        if (same < 2) return false
        return true
      }, [state.clock === 'install', !!state.pending])
      if (quiet && (state.pending || net.pending <= 0)) return
    }
    if (Date.now() > deadline) throw new Error(`settle: not quiet after 20 s (${net.pending} request(s) open, or a loading fallback is still shown)`)
    await new Promise((r) => setTimeout(r, 25))
  }
}

/** Signed-in pages: the document does not scroll (.cl-main does), so the window grows until the content fits (deterministic, capped). */
async function growToContent(page, net, state, viewport) {
  for (let i = 0; i < 8; i++) {
    const need = await page.evaluate(() => {
      let extra = Math.max(0, document.documentElement.scrollHeight - innerHeight)
      for (const el of document.querySelectorAll('.cl-main, .cl-nav, .cl-sidebar')) extra = Math.max(extra, el.scrollHeight - el.clientHeight)
      return innerHeight + extra
    })
    const h = Math.min(need, MAX_HEIGHT)
    if (h === viewport.height) return
    viewport.height = h
    await page.setViewportSize(viewport)
    await settle(page, net, state)
  }
  throw new Error('growToContent: height did not settle')
}

/** Two consecutive screenshots must be byte-equal (up to 10 tries), otherwise the state is unstable and fails. */
async function stableShot(page, state) {
  const opts = { animations: 'disabled', caret: 'hide', scale: 'css', fullPage: false }
  // three equal pictures in a row (motion states: 0.3 s apart, the chart library animates on its own timer, which Playwright cannot see)
  const need = 3
  let prev = await page.screenshot(opts)
  let equal = 1
  for (let tries = 1; tries <= 20; tries++) {
    if (state.motion) await new Promise((r) => setTimeout(r, 300))
    await frames(page, state)
    const cur = await page.screenshot(opts)
    if (prev.equals(cur)) {
      // a resize or focus can make the overlay thumb appear after the last settle(): such a picture is not final (a stopped clock never fades it, so it counts there)
      const thumb = state.clock !== 'install' && await page.evaluate(() => !!document.querySelector('.cl-oscroll-track[data-visible="true"]'))
      if (thumb) equal = 1
      else if (++equal >= need) return { buf: cur, tries }
    } else equal = 1
    prev = cur
  }
  throw new Error('unstable: 20 consecutive screenshots did not settle (or the overlay thumb never faded)')
}

/** A stopped fake clock leaves settle() without a real rendering frame (requestAnimationFrame is part of the clock): real time passes so the compositor produces one. */
async function realFrame(state) {
  if (state.clock === 'install') await new Promise((r) => setTimeout(r, 150))
}

/** Two rendering frames (real time when the fake clock is installed, see settle). */
async function frames(page, state) {
  if (state.clock === 'install') await new Promise((r) => setTimeout(r, 40))
  else await page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))))
}

/**
 * Dev console only: the component stack and the raw stack carry what identifies a build, not what the app looks like: asset file hashes, line:column
 * and the minified names of the frames. Replaced by fixed tokens, structure kept (same lines, same named/anonymous frames, same tabs), so the
 * console's layout and styling stay fully compared. Documented in styles.mjs (CAPTURE_NORMALISATION), README and the compare report.
 */
async function normaliseDevConsole(page) {
  await page.evaluate(() => {
    const root = document.querySelector('.cl-devconsole')
    if (!root) return
    // frames that have a source location (not "<div (<anonymous>)>"): the minified function name becomes "fn"
    for (const item of root.querySelectorAll('.cl-devconsole-component, .cl-devconsole-frame')) {
      const loc = item.querySelector('.cl-devconsole-loc')
      const fn = item.querySelector('.cl-devconsole-fn')
      if (loc && fn && /\/assets\//.test(loc.textContent ?? '')) fn.textContent = (fn.textContent ?? '').replace(/[^<>]+/, 'fn')
    }
    const TAGS = new Set(['a', 'b', 'i', 'p', 'q', 's', 'u', 'br', 'dd', 'dl', 'dt', 'em', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'hr', 'li', 'ol', 'td', 'th', 'tr', 'ul'])
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT)
    for (let n = walker.nextNode(); n; n = walker.nextNode()) {
      n.nodeValue = (n.nodeValue ?? '')
        .replace(/\/assets\/(.+?)-[A-Za-z0-9_-]{8}\.js/g, '/assets/$1.js')
        .replace(/\.js:\d+:\d+/g, '.js:L:C')
        .replace(/^(\s*at )[^\s(]+( \(https?:\/\/)/gm, '$1fn$2')
        // frames without a location whose name is a minified one- or two-letter identifier (not an HTML tag)
        .replace(/(^\s*at |<)([A-Za-z_$][\w$]?)( \(<anonymous>\))/gm, (m, pre, name, post) => (TAGS.has(name) ? m : `${pre}fn${post}`))
    }
  })
}

/** Canary: a 1 px outline on one element of one state, so the compare must find exactly that state. */
async function injectCanary(page) {
  const ok = await page.evaluate((sel) => {
    const el = [...document.querySelectorAll(sel)].find((e) => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 })
    if (!el) return false
    el.style.outline = '1px solid rgb(255, 0, 255)'
    return true
  }, CANARY_SELECTOR)
  if (!ok) throw new Error(`canary: no visible element for ${CANARY_SELECTOR}`)
}

function writeFile(rel, buf) {
  const file = path.join(OUT, rel)
  fs.mkdirSync(path.dirname(file), { recursive: true })
  fs.writeFileSync(file, buf)
}
// function declarations: hoisted, because the top-level await above runs before this part of the file is evaluated
function sha(buf) { return crypto.createHash('sha256').update(buf).digest('hex') }
function pngSize(buf) { return { width: buf.readUInt32BE(16), height: buf.readUInt32BE(20) } }
function mergeRanges(list) {
  const sorted = list.slice().sort((a, b) => a[0] - b[0])
  const out = []
  for (const [s, e] of sorted) {
    const last = out[out.length - 1]
    if (last && s <= last[1]) last[1] = Math.max(last[1], e)
    else out.push([s, e])
  }
  return out
}
