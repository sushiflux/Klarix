// Captures the manual's screenshots from the BUILT app (a folder with the Vite build) in headless Chromium: light theme, design
// "Klassisch", window 1440 px wide, device scale factor 2, made-up demo data (demo-data.mjs), the UI in the manual's language.
// Only the part being explained is cut out (element clip); numbered frames mark the controls the text refers to.
//
// Runs inside the Playwright container (see docs.ps1):  node capture-screenshots.mjs <dist-folder> <output-root> [lang] [only-id,...]
// Output: <output-root>/<lang>/bilder/<id>.png   (de -> docs/handbuch/de/bilder, en -> docs/handbuch/en/bilder)
import http from 'node:http'
import fs from 'node:fs'
import path from 'node:path'
import { chromium } from 'playwright'
import { mockApi, NOW } from './demo-data.mjs'

const [DIST, OUT, LANG_ARG, ONLY_ARG, REPORT] = process.argv.slice(2)
const LANGS = LANG_ARG && LANG_ARG !== 'all' ? [LANG_ARG] : ['de', 'en']
const ONLY = ONLY_ARG ? new Set(ONLY_ARG.split(',')) : null
const PORT = 5562
const MARK = '#d11a6a'
const MANUAL_BANK = 'Meine Sparkasse am Ort'

const MIME = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.woff2': 'font/woff2', '.json': 'application/json', '.png': 'image/png' }
const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://x')
  let file = path.join(DIST, decodeURIComponent(url.pathname))
  if (!file.startsWith(DIST) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(DIST, 'index.html')
  res.writeHead(200, { 'content-type': MIME[path.extname(file)] ?? 'application/octet-stream' })
  fs.createReadStream(file).pipe(res)
})
await new Promise((r) => server.listen(PORT, '127.0.0.1', r))

const DIALOG = '.cl-modal, .cl-dialog'
const ALL_SEEN = ['dashboard', 'accounts', 'bank-setup', 'transactions', 'budget', 'goals', 'debts', 'categories', 'anomalies', 'countdown', 'account', 'admin', 'about']

// Texts the script has to click, per language
const TXT = {
  de: { rose: 'Rose', share: 'Anteil', donut: 'Donut', line: 'Verlauf', list: 'Liste', otherBank: /Keine Bank in der Liste/, whatsNew: /Neuigkeiten/, bankSearch: 'Muster' },
  en: { rose: 'Rose', share: 'Share', donut: 'Donut', line: 'Line', list: 'List', otherBank: /No bank in the list/, whatsNew: /What.s new/i, bankSearch: 'Exam' },
}

/**
 * Shot description:
 *   id, path, h (viewport height), guest, opts (mock options), session (localStorage tweaks), act(page, t) (before the shot),
 *   clip (selectors: the picture is their union), marks ([selector, number, {inside}]), pad
 */
const SHOTS = [
  // ── first start and frame
  { id: 'login-setup', path: '/login', guest: true, opts: { setupRequired: true }, h: 900, clip: ['.cl-login-box'], pad: 28 },
  { id: 'login', path: '/login', guest: true, h: 800, clip: ['.cl-login-box'], pad: 28 },
  { id: 'layout', path: '/', h: 860, marks: [['.cl-sidebar', 1, { inside: true, offset: [150, 6] }], ['.cl-topbar', 2, { inside: true }], ['.cl-main', 3, { inside: true }]] },
  { id: 'topbar', path: '/', opts: { update: true }, h: 700, clip: ['.cl-topbar-actions'], pad: 10, marks: [['[data-hint="helper"]', 1, { below: true }], ['[data-hint="manual"]', 2, { below: true }], ['.cl-update-trigger, [class*="cl-update"]', 3, { below: true }], ['[data-hint="admin"]', 4, { below: true }], ['[data-hint="user-menu"]', 5, { below: true }]] },
  { id: 'usermenu', path: '/', h: 700, act: async (p) => { await p.evaluate(() => { const t = document.querySelector('.cl-topbar'); if (t) t.style.paddingRight = '40px' }); await p.locator('.cl-usergroup-name').click(); await p.waitForTimeout(400) }, clip: ['.cl-usergroup', '.cl-usermenu'], pad: 24 },
  { id: 'helper-hint', path: '/', h: 760, session: { screens: [] }, wait: 2500, act: async (p) => { await p.waitForSelector('.cl-helper-card[data-ready]', { timeout: 9000 }) }, clip: ['.cl-helper-spot', '.cl-helper-card'], pad: 120 },
  { id: 'helper-intro', path: '/', h: 760, session: { intro: false }, wait: 1800, act: async (p) => { await p.waitForSelector('.cl-helper-intro', { timeout: 9000 }); await p.waitForTimeout(600) }, clip: ['.cl-helper-intro'], pad: 28 },
  { id: 'whatsnew', path: '/profile?tab=help', h: 800, act: async (p, t) => { await p.getByRole('button', { name: t.whatsNew }).first().click(); await p.waitForTimeout(700) }, clip: [DIALOG], pad: 8 },
  { id: 'update-dialog', path: '/', opts: { update: true }, h: 900, act: async (p) => { await p.locator('.cl-update-trigger, [class*="cl-update-trigger"]').first().click(); await p.waitForTimeout(700) }, clip: [DIALOG], pad: 8 },

  // ── dashboard
  { id: 'dashboard-top', path: '/', h: 1100, clip: ['[data-hint="dash-accounts"]', '[data-hint="dash-kpis"]'], pad: 8, marks: [['[data-hint="dash-accounts"]', 1], ['[data-hint="dash-kpis"]', 2]] },
  { id: 'dashboard-charts', path: '/', h: 1200, wait: 1500, clip: ['[data-hint="dash-period"]', '[data-hint="dash-trend"]', '[data-hint="dash-categories"]'], pad: 10, marks: [['[data-hint="dash-period"]', 1], ['[data-hint="dash-trend"]', 2], ['[data-hint="dash-categories"]', 3]] },
  { id: 'dashboard-recent', path: '/', h: 1300, clip: ['[data-hint="dash-recent"]'], pad: 8, maxH: 560 },
  { id: 'dashboard-empty', path: '/', h: 800, opts: { noAccount: true }, clip: ['[data-hint="dash-empty"]'], pad: 12 },
  { id: 'dashboard-balance', path: '/?dialog=balance', h: 900, clip: [DIALOG], pad: 8 },

  // ── accounts and bank
  { id: 'accounts', path: '/accounts', w: 1100, h: 800, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="account-add"]', 1], ['[data-hint="account-card"]', 2], ['[data-hint="account-balance"]', 3], ['[data-hint="account-sync"]', 4], ['[data-hint="account-edit"]', 5]] },
  { id: 'bank-step1', path: '/accounts?dialog=add', h: 900, clip: [DIALOG], pad: 8 },
  { id: 'bank-manual', path: '/accounts?dialog=add', h: 1100, act: async (p) => { await p.locator('input').first().fill(MANUAL_BANK); await p.locator('.cl-modal-body p, .cl-dialog-body p').first().click(); await p.waitForTimeout(300); await p.locator('[data-hint="bank-blz"] input').first().fill('12345678'); await p.locator('[data-hint="bank-url"] input').first().fill('https://banking.example.org/fints'); await p.waitForTimeout(400) }, clip: [DIALOG], pad: 8, marks: [['[data-hint="bank-name"]', 1], ['[data-hint="bank-blz"]', 2], ['[data-hint="bank-url"]', 3]] },
  { id: 'bank-step2', path: '/accounts?dialog=add', h: 1100, act: async (p) => { await p.locator('input').first().click(); await p.locator('.cl-bank-option', { hasText: 'Postbank' }).first().click(); await p.getByRole('button', { name: /Weiter|Next/ }).click(); await p.waitForTimeout(700) }, clip: [DIALOG], pad: 8, marks: [['[data-hint="bank-credentials"]', 1], ['[data-hint="bank-iban"]', 2]] },
  { id: 'sync-tan', path: '/accounts', h: 900, opts: { tan: true }, act: async (p) => { await p.locator('[data-hint="account-sync"]').first().click(); await p.waitForTimeout(3500) }, clip: [DIALOG], pad: 8 },
  { id: 'account-edit', path: '/accounts?dialog=edit&account=1', h: 900, clip: [DIALOG], pad: 8 },

  // ── transactions
  { id: 'transactions-list', path: '/transactions?view=list', h: 1500, clip: ['.cl-page'], pad: 8, maxH: 760, marks: [['[data-hint="sync"]', 1], ['[data-hint="filters"]', 2], ['[data-hint="list"]', 3]] },
  { id: 'transactions-calendar', path: '/transactions', h: 1200, wait: 1000, act: async (p) => { await p.getByRole('button', { name: /ausklappen|Expand calendar/ }).first().click(); await p.waitForTimeout(700) }, clip: ['[data-hint="calendar"]'], pad: 8 },
  { id: 'transactions-menu', path: '/transactions?view=list', h: 1500, act: async (p) => { await p.locator('button[aria-haspopup="menu"]').nth(1).click(); await p.waitForTimeout(500) }, clip: ['[data-hint="list"]', '[role="menu"]'], pad: 8, maxH: 560 },
  { id: 'transactions-detail', path: '/transactions?view=list&detail=107', h: 1500, clip: ['.cl-tx-detail-row'], pad: 16 },
  { id: 'transactions-recurring', path: '/transactions?view=list&dialog=recurring&for=102', h: 900, clip: [DIALOG], pad: 8 },

  // ── categories
  { id: 'categories', path: '/categories?parent=4', w: 1100, h: 900, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="categories-tabs"]', 1], ['[data-hint="categories-parents"]', 2], ['[data-hint="categories-add-parent"]', 3], ['[data-hint="categories-subs"]', 4]] },
  { id: 'category-dialog', path: '/categories?dialog=new', h: 1100, clip: [DIALOG], pad: 8 },
  { id: 'categories-payment', path: '/categories?tab=payment-methods', w: 1100, h: 800, clip: ['.cl-page'], pad: 8 },

  // ── budget
  { id: 'budget', path: '/budget', w: 1100, h: 1000, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="budget-kpis"]', 1], ['[data-hint="budget-add"]', 2], ['[data-hint="budget-cards"]', 3], ['[data-hint="budget-progress"]', 4]] },
  { id: 'budget-dialog', path: '/budget?dialog=new', h: 800, clip: [DIALOG], pad: 8 },

  // ── anomalies
  { id: 'anomalies', path: '/anomalies', w: 1100, h: 900, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="anomalies-kind"]', 1], ['[data-hint="anomalies-change"]', 2]] },

  // ── goals and debts
  { id: 'goals', path: '/goals', w: 1100, h: 1100, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="goals-add"]', 1], ['[data-hint="goals-stats"]', 2], ['[data-hint="goals-card"]', 3], ['[data-hint="goals-deposit"]', 4]] },
  { id: 'goal-dialog', path: '/goals?dialog=new', h: 1100, clip: [DIALOG], pad: 8 },
  { id: 'goal-deposit', path: '/goals?dialog=deposit&goal=201', h: 800, clip: [DIALOG], pad: 8 },
  { id: 'debts', path: '/debts', w: 1100, h: 1100, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="debts-add"]', 1], ['[data-hint="debts-stats"]', 2], ['[data-hint="debts-card"]', 3], ['[data-hint="debts-pay"]', 4]] },
  { id: 'debt-dialog', path: '/debts?dialog=new', h: 1400, clip: [DIALOG], pad: 8 },
  { id: 'debt-pay', path: '/debts?dialog=pay&debt=301', h: 900, clip: [DIALOG], pad: 8 },

  // ── countdown
  { id: 'countdown', path: '/countdown', w: 1100, h: 900, clip: ['[data-hint="countdown-main"]', '[data-hint="countdown-details"]', '[data-hint="countdown-select"]', '[data-hint="countdown-continue"]'], pad: 16, marks: [['[data-hint="countdown-main"]', 1], ['[data-hint="countdown-details"]', 2], ['[data-hint="countdown-select"]', 3], ['[data-hint="countdown-continue"]', 4]] },

  // ── my account
  { id: 'account', path: '/profile?tab=profile', w: 1100, h: 700, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="account-tabs"]', 1], ['[data-hint="account-profile"]', 2]] },
  { id: 'account-appearance', path: '/profile?tab=appearance', w: 1100, h: 1400, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="account-appearance"]', 1]] },
  { id: 'account-security', path: '/profile?tab=security', w: 1100, h: 1700, opts: { passkeys: true }, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="account-password"]', 1], ['[data-hint="account-twofa"]', 2], ['[data-hint="account-passkeys"]', 3]] },

  // ── app administration
  { id: 'admin-general', path: '/admin?tab=general', w: 1100, h: 1100, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="admin-tabs"]', 1], ['[data-hint="admin-modules"]', 2], ['[data-hint="admin-announcement"]', 3], ['[data-hint="admin-save"]', 4]] },
  { id: 'admin-security', path: '/admin?tab=security', w: 1100, h: 900, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="admin-policy"]', 1]] },
  { id: 'admin-system', path: '/admin?tab=system', w: 1100, h: 1400, clip: ['.cl-page'], pad: 8, marks: [['[data-hint="admin-maintenance"]', 1]] },
  { id: 'admin-server', path: '/admin?tab=server', w: 1100, h: 1300, clip: ['.cl-page'], pad: 8 },
  { id: 'admin-users', path: '/admin?tab=users', w: 1100, h: 900, clip: ['.cl-page'], pad: 8 },
  { id: 'admin-user-dialog', path: '/admin?tab=users&dialog=create', h: 1100, clip: [DIALOG], pad: 8 },
  { id: 'admin-log', path: '/admin?tab=log', w: 1100, h: 1000, clip: ['.cl-page'], pad: 8 },
  { id: 'stepup', path: '/admin?tab=general', h: 900, opts: { stepUp: true }, act: async (p) => { await p.locator('[data-hint="admin-save"]').click(); await p.waitForTimeout(900) }, clip: [DIALOG], pad: 8 },

  // ── about
  { id: 'about', path: '/profile?tab=help', w: 1100, h: 900, clip: ['.cl-page'], pad: 8 },
]

const browser = await chromium.launch()
const results = []

/** Union of the first element of each selector, in viewport coordinates. */
async function unionRect(page, selectors) {
  return page.evaluate((sels) => {
    let r = null
    for (const sel of sels) {
      const el = [...document.querySelectorAll(sel)].find((e) => { const b = e.getBoundingClientRect(); return b.width > 0 && b.height > 0 })
      if (!el) continue
      const b = el.getBoundingClientRect()
      r = r ? { x1: Math.min(r.x1, b.left), y1: Math.min(r.y1, b.top), x2: Math.max(r.x2, b.right), y2: Math.max(r.y2, b.bottom) } : { x1: b.left, y1: b.top, x2: b.right, y2: b.bottom }
    }
    return r
  }, selectors)
}

/** Draws a frame and a numbered badge over each marked control (above everything, no layout change). Returns what was found. */
async function drawMarks(page, marks) {
  return page.evaluate(([marks, color]) => {
    const found = []
    for (const [sel, n, o = {}] of marks) {
      const el = [...document.querySelectorAll(sel)].find((e) => { const b = e.getBoundingClientRect(); return b.width > 0 && b.height > 0 })
      if (!el) { found.push([sel, false]); continue }
      const b = el.getBoundingClientRect()
      const frame = document.createElement('div')
      frame.setAttribute('data-doc-mark', '')
      frame.style.cssText = `position:fixed;left:${b.left - 3}px;top:${b.top - 3}px;width:${b.width + 6}px;height:${b.height + 6}px;border:2px solid ${color};border-radius:8px;pointer-events:none;z-index:2147483000;box-sizing:border-box;`
      const badge = document.createElement('div')
      badge.setAttribute('data-doc-mark', '')
      const inside = o.inside
      badge.textContent = String(n)
      const [ox, oy] = o.offset ?? [0, 0] // optional nudge of an inside badge (e.g. to sit beside the wordmark)
      const bl = o.below ? b.left + b.width / 2 - 13 : inside ? b.left + 8 + ox : b.left - 14
      const bt = o.below ? b.bottom - 8 : inside ? b.top + 8 + oy : b.top - 14
      badge.style.cssText = `position:fixed;left:${bl}px;top:${bt}px;width:26px;height:26px;border-radius:50%;background:${color};color:#fff;font:700 14px/26px Inter,system-ui,sans-serif;text-align:center;pointer-events:none;z-index:2147483001;box-shadow:0 1px 4px rgba(0,0,0,.35);`
      document.body.append(frame, badge)
      found.push([sel, true])
    }
    return found
  }, [marks, MARK])
}

for (const lang of LANGS) {
  const outDir = path.join(OUT, lang, 'bilder')
  fs.mkdirSync(outDir, { recursive: true })
  for (const shot of SHOTS) {
    if (ONLY && !ONLY.has(shot.id)) continue
    const W = shot.w ?? 1440
    const ctx = await browser.newContext({ viewport: { width: W, height: shot.h ?? 900 }, deviceScaleFactor: 2, reducedMotion: 'reduce', colorScheme: 'light', locale: lang === 'de' ? 'de-DE' : 'en-GB', timezoneId: 'Europe/Berlin' })
    const page = await ctx.newPage()
    const errs = []
    page.on('pageerror', (e) => errs.push('pageerror: ' + e.message))
    page.on('console', (m) => { if (m.type() === 'error' && !/Failed to load resource/.test(m.text())) errs.push('console: ' + m.text()) })
    try {
      await page.clock.setFixedTime(new Date(NOW))
      const seen = { intro: true, screens: ALL_SEEN, ...(shot.session ?? {}) }
      await page.addInitScript(([lang, guest, seen]) => {
        localStorage.setItem('klarix_theme', 'light'); localStorage.setItem('klarix_design', 'klassisch'); localStorage.setItem('klarix_lang', lang)
        if (!guest) {
          localStorage.setItem('klarix_token', 'demo-' + Math.random().toString(36).slice(2))
          localStorage.setItem('klarix_user', JSON.stringify({ userId: 1, username: 'mia', displayName: 'Mia Berger', role: 'Administrator', mustChangePassword: false, mustSetup2FA: false, showCountdown: false }))
        }
        localStorage.setItem('klarix_helper_seen', JSON.stringify(seen))
      }, [lang, !!shot.guest, seen])
      const opts = shot.opts ?? {}
      await mockApi(page, lang, opts)
      if (opts.noAccount) await page.route('**/api/accounts', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }))
      if (opts.stepUp) await page.route('**/api/app-settings', (r) => r.request().method() === 'PUT'
        ? r.fulfill({ status: 403, contentType: 'application/json', body: JSON.stringify({ code: 'auth.step_up_required', message: 'x', errorId: 'x' }) }) : r.fallback())
      await page.goto(`http://127.0.0.1:${PORT}${shot.path}`)
      // Dialog pictures: a calm, opaque backdrop instead of the dimmed page behind
      if (shot.clip?.includes(DIALOG)) await page.addStyleTag({ content: '.cl-modal-overlay, .cl-dialog-overlay { background: #e8ecf4 !important; backdrop-filter: none !important; }' })
      await page.waitForTimeout(shot.wait ?? 1100)
      if (shot.act) await shot.act(page, TXT[lang])
      await page.waitForTimeout(250)

      let markResult = []
      if (shot.marks) markResult = await drawMarks(page, shot.marks)
      const missing = markResult.filter(([, ok]) => !ok).map(([s]) => s)

      let clip
      if (shot.clip) {
        const r = await unionRect(page, shot.clip)
        if (!r) throw new Error('clip target not found: ' + shot.clip.join(' | '))
        // marks stick out a little to the top left of their control: keep them inside the picture
        const m = await page.evaluate(() => [...document.querySelectorAll('[data-doc-mark]')].map((e) => { const b = e.getBoundingClientRect(); return [b.left, b.top, b.right, b.bottom] }))
        let [x1, y1, x2, y2] = [r.x1, r.y1, r.x2, r.y2]
        const pad = shot.pad ?? 8
        x1 -= pad; y1 -= pad; x2 += pad; y2 += pad
        for (const [a, b2, c, d] of m) {
          if (a >= x1 - 24 && c <= x2 + 24 && b2 >= y1 - 24 && d <= y2 + 24) { x1 = Math.min(x1, a - 4); y1 = Math.min(y1, b2 - 4); x2 = Math.max(x2, c + 4); y2 = Math.max(y2, d + 4) }
        }
        const vh = shot.h ?? 900
        x1 = Math.max(0, Math.floor(x1)); y1 = Math.max(0, Math.floor(y1)); x2 = Math.min(W, Math.ceil(x2)); y2 = Math.min(vh, Math.ceil(y2))
        if (shot.maxH) y2 = Math.min(y2, y1 + shot.maxH)
        clip = { x: x1, y: y1, width: x2 - x1, height: y2 - y1 }
      }
      await page.screenshot({ path: path.join(outDir, `${shot.id}.png`), ...(clip ? { clip } : {}) })
      results.push({ lang, id: shot.id, ok: true, size: clip ? `${clip.width}x${clip.height}` : 'viewport', missingMarks: missing, errs })
    } catch (e) {
      results.push({ lang, id: shot.id, ok: false, error: String(e.message).split('\n')[0], errs })
    }
    await ctx.close()
  }
}
await browser.close()
server.close()
const bad = results.filter((r) => !r.ok || r.missingMarks?.length || r.errs.length)
if (REPORT) fs.writeFileSync(REPORT, JSON.stringify(results, null, 1))
console.log(`shots ${results.length}, problems ${bad.length}`)
for (const b of bad) console.log(JSON.stringify({ lang: b.lang, id: b.id, ok: b.ok, error: b.error, missing: b.missingMarks, errs: b.errs?.slice(0, 2) }))
