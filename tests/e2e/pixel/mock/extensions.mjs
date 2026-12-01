// Additive options on top of the frozen manual mock (demo-data.mjs, a verbatim copy that is never edited). Playwright answers a request with
// the route registered LAST first, so everything here is registered after mockApi() and falls back to it with route.fallback().
// All names, amounts and texts are invented.
import { build, VERSION } from './demo-data.mjs'

const json = (route, body, status = 200) => route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(body) })
const apiError = (route, status, code, message, extra = {}) => json(route, { code, message, errorId: 'A1B2C3D4E5', ...extra }, status)

// The server's messages are always German (backend contract), whatever the UI language
const TEXT = {
  badLogin: 'Benutzername oder Passwort ist falsch.',
  maintenance: 'Klarix wird gerade gewartet. Bitte versuche es gleich noch einmal.',
  stepUp: 'Bitte bestätige diese Aktion mit deinem Passwort.',
}

/**
 * Options (all optional):
 *   empty         every list answers [] (accounts, transactions, budgets, goals, debts, categories, lenders, payment methods, recurring, anomalies)
 *   noAccount     only /api/accounts and /api/bank-connections answer [] (same as the manual's option)
 *   login2fa      POST /auth/login answers the second-factor challenge (TOTP and security key)
 *   loginFail     POST /auth/login answers 401 auth.invalid_credentials
 *   maintenance   every call except version/health/public settings answers 503 maintenance
 *   offline       every /api call is aborted (connection refused)
 *   stepUp        PUT /app-settings answers 403 auth.step_up_required
 *   crash         GET /goals answers goals whose name is an object: React throws its own (bundle independent) error #31 while rendering
 *   whatsNewAuto  "What's new" opens by itself (autoOpen true)
 *   hang          list of path regexes (strings) that never get an answer (loading states)
 *   syncError     the bank sync ends with an error
 *   tanManual     the bank sync asks for a TAN to be typed (no app-confirmation medium)
 *   covTx         transactions: the SEPA direct debit is "upcoming" (pending with mandate), sub-category bookings carry their parent
 *   covWhatsNew   "What's new" with two entries (one with platforms) and lines of every category and a maintenance line
 *   covUpdate     update available, release notes with a heading, a list and a closing paragraph
 *   loginFields   POST /auth/login answers 400 validation_failed with field messages
 *   covTx11       transactions: a booking with a note, and the "recurring?" suggestion that matches a booking (pattern of the client rule)
 *   covEmptyBudgets / covEmptyAnomalies  the list answers []
 *   covDebtUnknown the first debt has an instalment below its monthly interest (never repaid): payoff date and total cost are unknown
 *   covCatForeign  the main category "Freizeit"/"Leisure" (id 4) belongs to another account: the add button of its sub-panel is disabled and a note says why
 *   covCmFieldError  POST/PUT/DELETE of /categories, /payment-methods and /lenders answer 400 validation_failed with a message for the icon (categories also for the parent)
 *   covLicenses  GET /about/licenses answers a list with a paragraph, a list, a table and three components (one with meta lines and a long text, one short, one without text)
 *   hangChunk     list of page chunk names (e.g. 'Goals'): the script file of that lazily loaded page never arrives (the loading fallback of the router stays)
 *   covSrvLevels  server tab: CPU and one drive critical, memory and the second drive on warn, database connections critical, cache hit ratio on warn, deadlocks
 *   covEmptyUsers / covEmptyLog  the user list / the activity log answers nothing
 *   covLog        activity log with 120 entries (three pages), among them an unknown action and the category "Error"
 *   covChannelError  PUT /app-settings answers 400 validation_failed with a message for the update channel
 *   covBudget12   three budgets: one fine, one nearly used up (warn), one overspent (over)
 *   covBudgetAllPlanned  every category has a budget; covNoCategories  there are no categories
 *   budgetFieldError  POST /budgets answers 400 validation_failed with a message for the category
 *   covTxManual   two bookings were entered by hand (not bank-synced), so the bulk bar offers the delete button for them
 *   covRecInactive  the second recurring booking is switched off, the third has no account name
 *   covCal        recurring bookings on days 1, 2, 6, 7 and 26 of every month, each day with an income and an expense (net positive or negative)
 *   failWrite     list of path regexes (strings): POST/PUT/PATCH/DELETE of these paths answer 500 server.error
 *   covSyncError  the first bank account shows a failed sync with its error text
 *   hangWrite     list of path regexes (strings): POST/PUT/PATCH/DELETE of these paths are never answered (a save that is still running), GET is answered as usual
 *   covDash       dashboard with eight categories (more than the five of the table), invented amounts
 *   covDashEmpty  dashboard whose charts have nothing to show (no trend, no category spending)
 *   covNegAcc     the second account has a negative balance
 *   hangLater     list of path regexes (strings): the first request of each is answered, every later one stays open (a reload that is still running)
 *   announcementType  'warning' | 'error': the announcement banner of that type is on
 *   channel       'dev' | 'nightly' | 'beta': GET /version answers that channel with its symbol
 *   covEmptyLists goals and debts answer [] (accounts stay)
 *   fail          list of path regexes (strings): GET answers 500 server.error (a failed load)
 *   stepUpOk      POST /auth/step-up answers a token
 *   covGoals      the first goal is late (deadline before the fixed date)
 *   covBudget     every budget has spent half as much again as planned
 *   twofaSetup    POST /profile/2fa/setup and /confirm answer a QR code, a key and recovery codes
 *   pwdOk         PUT /profile/password answers a new token
 *   setupFields   POST /auth/setup answers 400 setup.code_invalid
 */
export async function mockExtensions(page, lang, opts = {}) {
  const L = TEXT
  const d = build(lang)
  const hang = (opts.hang ?? []).map((s) => new RegExp(s))
  const failWrite = (opts.failWrite ?? []).map((s) => new RegExp(s))
  const hangWrite = (opts.hangWrite ?? []).map((s) => new RegExp(s))
  const hangLater = (opts.hangLater ?? []).map((s) => ({ re: new RegExp(s), seen: 0 }))
  const SETTINGS = {
    featureGoals: true, featureDebts: true, featureBudgets: true, announcementEnabled: true,
    announcementText: lang === 'de' ? 'Wartung am Freitag von 22:00 bis 23:00 Uhr.' : 'Maintenance on Friday from 10 pm to 11 pm.', announcementType: opts.announcementType,
    maintenanceEnabled: false, maintenanceMessage: lang === 'de' ? 'Klarix ist gleich wieder da.' : 'Klarix will be back in a moment.', securityMinPasswordLength: 8, securityRequireUppercase: false, securityRequireNumber: false,
    securityRequire2FA: false, updateCheckEnabled: true, updateChannel: 'auto',
  }
  const SYMBOL = { dev: '</>', nightly: 'α', beta: 'β' }

  // page chunks held back on purpose: the lazily loaded page never arrives, so the loading fallback stays (registered first, never answered)
  if (opts.hangChunk?.length) await page.route(new RegExp('/assets/(' + opts.hangChunk.join('|') + ')-[^/]*\\.js$'), () => {})
  await page.route(/\/api\//, (route) => {
    const req = route.request()
    const u = new URL(req.url())
    const p = u.pathname.replace(/^\/api/, '')
    const method = req.method()

    if (opts.offline) return route.abort('connectionrefused')
    const later = hangLater.find((h) => h.re.test(p))
    if (later && method === 'GET' && ++later.seen > 1) return // the first answer came, the next ones never do
    if (method !== 'GET' && failWrite.some((r) => r.test(p))) return apiError(route, 500, 'server.error', 'Der Server konnte die Anfrage nicht verarbeiten.')
    if (method !== 'GET' && hangWrite.some((r) => r.test(p))) return
    if (hang.some((r) => r.test(p))) return // never answered: the request stays pending on purpose
    if (opts.maintenance && !['/version', '/health', '/app-settings/public', '/auth/rules', '/auth/setup-required'].includes(p)) {
      return apiError(route, 503, 'maintenance', L.maintenance)
    }
    if (opts.empty && method === 'GET' && ['/accounts', '/bank-connections', '/transactions', '/budgets', '/goals', '/debts', '/categories', '/lenders',
      '/payment-methods', '/recurring-transactions', '/recurring-transactions/suggestions', '/anomalies'].includes(p)) return json(route, [])
    if (opts.empty && p === '/dashboard') {
      return json(route, { balance: 0, income: 0, expenses: 0, incomeYtd: 0, expensesYtd: 0, recurringForecast: 0, categorySpending: [], trend: [], recentTransactions: [], budgetProgress: [] })
    }
    if (opts.fail && method === 'GET' && opts.fail.some((s) => new RegExp(s).test(p))) return apiError(route, 500, 'server.error', 'Der Server konnte die Anfrage nicht verarbeiten.')
    if (opts.covEmptyLists && method === 'GET' && (p === '/goals' || p === '/debts')) return json(route, [])
    if (opts.stepUpOk && p === '/auth/step-up' && method === 'POST') return json(route, { stepUpToken: 'pixel-step-up', expiresInSeconds: 300 })
    if (opts.covGoals && p === '/goals' && method === 'GET') return json(route, d.goals.map((g, i) => (i === 0 ? { ...g, deadline: '2026-10-01' } : g)))
    if (opts.covBudget && p === '/budgets' && method === 'GET') return json(route, d.budgets.map((b) => ({ ...b, actual: Math.round(b.plannedAmount * 1.5 * 100) / 100 })))
    if (opts.covTx11 && p === '/transactions' && method === 'GET') return json(route, d.tx.map((t, i) => (i === 4 ? { ...t, notes: 'Reference: quarterly service invoice' } : t)))
    if (opts.covTx11 && p === '/recurring-transactions/suggestions' && method === 'GET') {
      return json(route, [{ pattern: 'bio markt grün', description: d.tx[6].description, amount: 41.8, type: 'Expense', categoryId: 1, categoryName: d.L.cats.food, categoryColor: '#16a34a', accountId: 1, occurrences: 4, suggestedDayOfMonth: 18, lastDate: '2026-11-18' }])
    }
    if (opts.covDebtUnknown && p === '/debts' && method === 'GET') return json(route, d.debts.map((x, i) => (i === 0 ? { ...x, monthlyPayment: 20 } : x)))
    if (opts.covSrvLevels && p === '/system/server-stats' && method === 'GET') {
      return json(route, { cpu: 93, memUsedBytes: 13e9, memTotalBytes: 16e9, hostname: 'klarix-server', os: 'Ubuntu 24.04', dotnetVersion: '11.0.0', cpuCores: 8,
        drives: [{ name: '/data', totalBytes: 5e11, usedBytes: 4.75e11, isAppDrive: true }, { name: '/backup', totalBytes: 1e12, usedBytes: 6.5e11, isAppDrive: false }] })
    }
    if (opts.covSrvLevels && p === '/system/db-stats' && method === 'GET') {
      return json(route, { dbSize: '48 MB', dbSizeBytes: 5e7, activeConnections: 90, maxConnections: 100, commits: 12034, rollbacks: 12, cacheHitRatio: 85.5, deadlocks: 2, tempFiles: 0, startedAt: '2026-11-20T08:00:00Z' })
    }
    if (opts.covEmptyUsers && p === '/users' && method === 'GET') return json(route, [])
    if (opts.covEmptyLog && p === '/activity-log' && method === 'GET') return json(route, { items: [], total: 0, page: 1, pageSize: 50 })
    if (opts.covLog && p === '/activity-log' && method === 'GET') {
      const page = Number(u.searchParams.get('page') ?? '1') || 1
      const extra = [{ id: 901, userId: 1, username: 'system', action: 'ExampleEvent', category: 'Error', occurredAt: '2026-11-22T06:30:00Z', detail: 'Example failure detail', ipAddress: '192.0.2.50' },
        { id: 902, userId: 1, username: 'system', action: 'ExampleOther', category: 'Data', occurredAt: '2026-11-21T06:30:00Z', ipAddress: '192.0.2.51' }]
      return json(route, { items: [...d.log, ...extra], total: 120, page, pageSize: 50 })
    }
    if (opts.covChannelError && p === '/app-settings' && method === 'PUT') {
      return apiError(route, 400, 'validation_failed', 'Die Eingaben sind nicht gültig.', { fields: { updateChannel: 'Dieser Kanal ist nicht erlaubt.' } })
    }
    if (opts.covLicenses && p === '/about/licenses' && method === 'GET') {
      const longText = Array.from({ length: 30 }, (_, i) => `Example licence text, line ${i + 1}: the terms of this invented licence are only here to fill the box.`).join('\n')
      const body = [
        '# Third-party licences', '',
        'This list is an invented example with `inline code` in its text and a second sentence that is long enough to wrap in a narrow window.', '',
        '## Frontend', '',
        '- Alpha library: `MIT`', '- Beta library: Apache-2.0, see `NOTICE`', '',
        '| Component | Licence |', '|---|---|', '| Alpha library | MIT |', '| Beta library | Apache-2.0 |', '',
        '### Inter', '- Licence: SIL Open Font License 1.1', '- Copyright: Example authors', '- Source: https://example.org/inter', '```', longText, '```', '',
        '### React', '- Licence: MIT', '- Version: 19.0.0', '```', 'Example licence text, short.', '```', '',
        '### Example library', '- Licence: Apache-2.0', '',
      ].join('\n')
      return route.fulfill({ status: 200, contentType: 'text/markdown; charset=utf-8', body })
    }
    if (opts.covCatForeign && p === '/categories' && method === 'GET') return json(route, d.catList.map((c) => (c.id === 4 ? { ...c, userId: 2 } : c)))
    if (opts.covCmFieldError && method !== 'GET' && /^\/(categories|payment-methods|lenders)(\/\d+)?$/.test(p)) {
      const fields = p.startsWith('/categories')
        ? { parentCategoryId: 'Diese Hauptkategorie darf keine Unterkategorie sein.', icon: 'Dieses Symbol ist nicht erlaubt.' }
        : { icon: 'Dieses Symbol ist nicht erlaubt.' }
      return apiError(route, 400, 'validation_failed', 'Die Eingaben sind nicht gültig.', { fields })
    }
    if (opts.covEmptyBudgets && p === '/budgets' && method === 'GET') return json(route, [])
    if (opts.covEmptyAnomalies && p === '/anomalies' && method === 'GET') return json(route, [])
    if (opts.covNoCategories && p === '/categories' && method === 'GET') return json(route, [])
    if ((opts.covBudget12 || opts.covBudgetAllPlanned) && p === '/budgets' && method === 'GET') {
      const cat = (id) => { const c = d.catList.find((x) => x.id === id); return { id: c.id, name: c.name, color: c.color, icon: c.icon, isDefault: c.isDefault } }
      const rows = opts.covBudgetAllPlanned
        ? d.catList.map((c, i) => ({ id: 400 + i, categoryId: c.id, plannedAmount: 100, month: 11, year: 2026, actual: 40, category: cat(c.id) }))
        : [[1, 400, 120], [2, 1000, 900], [3, 100, 150]].map(([categoryId, plannedAmount, actual], i) => ({ id: 400 + i, categoryId, plannedAmount, month: 11, year: 2026, actual, category: cat(categoryId) }))
      return json(route, rows)
    }
    if (opts.budgetFieldError && p === '/budgets' && method !== 'GET') return apiError(route, 400, 'validation_failed', 'Die Eingaben sind nicht gültig.', { fields: { categoryId: 'Für diese Kategorie gibt es in diesem Monat schon ein Budget.' } })
    if (opts.covTxManual && p === '/transactions' && method === 'GET') return json(route, d.tx.map((t, i) => (i === 5 || i === 7 ? { ...t, isBankSynced: false } : t)))
    if (opts.covCal && p === '/recurring-transactions' && method === 'GET') {
      const mk = (id, description, amount, type, dayOfMonth) => ({ id, description, amount, type, categoryId: 1, accountId: 1, categoryName: d.L.cats.food, categoryColor: '#16a34a', accountName: d.accounts[0].account.name, dayOfMonth, endDate: null, isActive: true, createdAt: '2026-01-01T00:00:00', monthlyOverrides: {} })
      return json(route, [
        mk(901, 'Salary Pixel Ltd', 2500, 'Income', 1), mk(902, 'Rent Pixel House', 900, 'Expense', 1),
        mk(903, 'Insurance Demo', 120, 'Expense', 2), mk(904, 'Refund Demo', 30, 'Income', 2),
        mk(905, 'Gym Demo', 35, 'Expense', 6), mk(906, 'Bonus Demo', 100, 'Income', 6),
        mk(907, 'Subscription Demo', 12, 'Expense', 7), mk(908, 'Interest Demo', 4, 'Income', 7),
        mk(909, 'Utilities Demo', 80, 'Expense', 26), mk(910, 'Credit Demo', 40, 'Income', 26),
      ])
    }
    if (opts.covRecInactive && p === '/recurring-transactions' && method === 'GET') return json(route, d.recurring.map((r, i) => (i === 1 ? { ...r, isActive: false } : i === 2 ? { ...r, accountName: null } : r)))
    if (opts.covSyncError && p === '/bank-connections' && method === 'GET') {
      return json(route, d.bankConnections.map((c, i) => (i === 0 ? { ...c, accounts: c.accounts.map((a) => ({ ...a, syncStatus: 'Error', lastError: 'Die Bank hat die Anfrage abgelehnt (9210). Fehler-ID A1B2C3D4E5' })) } : c)))
    }
    if (opts.covDash && p === '/dashboard' && method === 'GET') {
      const extra = [['Insurance', '#0ea5e9', 60], ['Gifts', '#a855f7', 45], ['Clothing', '#14b8a6', 38.4]]
      return json(route, { ...d.totalDash, categorySpending: [...d.totalDash.categorySpending, ...extra.map(([name, color, amount], i) => ({ id: 60 + i, name, color, amount, children: [] }))] })
    }
    if (opts.covDashEmpty && p === '/dashboard' && method === 'GET') return json(route, { ...d.totalDash, categorySpending: [], trend: [], recentTransactions: [] })
    if (opts.covNegAcc && p === '/accounts' && method === 'GET') {
      return json(route, d.accounts.map((a, i) => (i === 1 ? { ...a, balance: -120.5, bankBalance: -120.5 } : a)))
    }
    if (opts.announcementType && (p === '/app-settings' || p === '/app-settings/public') && method === 'GET') return json(route, SETTINGS)
    if (opts.channel && p === '/version' && method === 'GET') {
      return json(route, { version: VERSION.version, releaseVersion: VERSION.releaseVersion, channel: opts.channel, symbol: SYMBOL[opts.channel], display: VERSION.display + ' (' + SYMBOL[opts.channel] + ')' })
    }
    if (opts.covTx && p === '/transactions' && method === 'GET') {
      const parent = { id: 4, name: d.L.cats.leisure, color: '#ec4899' }
      return json(route, d.tx.map((t, i) => ({
        ...t,
        ...(i === 7 ? { isPending: true, endToEndReference: 'E2E-2026-0815', customerReference: 'KD-4711' } : {}),
        ...(t.category && [41, 42].includes(t.category.id) ? { category: { ...t.category, parentCategory: parent } } : {}),
      })))
    }
    if (opts.covWhatsNew && (p === '/whats-new' || p === '/whats-new/history')) {
      const line = (category, emoji, text, maintenance = false) => ({ category, emoji, text, maintenance })
      const content = {
        areas: [{ name: d.L.whatsNew.areas[0].name, isGeneral: false, lines: [
          line('new', '✨', 'A new look.'), line('change', '🔄', 'A changed behaviour.'), line('fix', '🐛', 'A fixed problem.'),
          line('removed', '🗑️', 'A removed feature.'), line('deprecated', '⚠️', 'A feature that will go away.'), line('security', '🔒', 'A security hardening.'),
          line('', '🛠️', 'Maintenance of the build.', true)] }],
        adminAreas: d.L.whatsNew.adminAreas,
      }
      const entries = [
        { version: 'v2026.11.12', display: 'v2026.11.12', channel: 'release', platforms: 'Docker, Windows', content: { en: content, de: content } },
        { version: 'v2026.11.11', display: 'v2026.11.11', channel: 'release', platforms: '', content: { en: content, de: content } },
      ]
      return json(route, { currentVersion: 'v2026.11.12', display: 'v2026.11.12', channel: 'release', autoOpen: false, entries })
    }
    if (opts.covUpdate && (p === '/updates' || p === '/updates/check')) {
      const notes = ['## New', '- First entry of the release notes', '- Second entry', '', 'A closing paragraph of the release notes, written as plain text.'].join('\n')
      return json(route, { status: 'update_available', currentVersion: VERSION.version, currentDisplay: VERSION.display, currentChannel: 'release', checkChannel: 'release', updateAvailable: true,
        checkedAt: '2026-11-26T08:00:00Z', platform: 'docker', command: 'docker compose pull && docker compose up -d',
        latest: { tag: 'v2026.12.3', version: 'v2026.12.3', display: 'v2026.12.3', channel: 'release', publishedAt: '2026-11-25T10:00:00Z', url: 'https://example.org/releases/v2026.12.3', notes } })
    }
    if (opts.loginFields && p === '/auth/login' && method === 'POST') {
      return apiError(route, 400, 'validation_failed', 'Die Eingaben sind nicht gültig.', { fields: { username: 'Der Benutzername ist zu kurz.', password: 'Das Passwort fehlt.' } })
    }
    if (opts.twofaSetup && p === '/profile/2fa/setup' && method === 'POST') {
      return json(route, { manualEntryKey: 'JBSW Y3DP EHPK 3PXP', qrCodeDataUri: 'data:image/svg+xml;utf8,<svg xmlns="http://www.w3.org/2000/svg" width="160" height="160"><rect width="160" height="160" fill="white"/><rect x="16" y="16" width="48" height="48"/><rect x="96" y="16" width="48" height="48"/><rect x="16" y="96" width="48" height="48"/></svg>' })
    }
    if (opts.twofaSetup && p === '/profile/2fa/confirm' && method === 'POST') {
      return json(route, { recoveryCodes: ['A1B2-C3D4', 'E5F6-G7H8', 'J9K1-L2M3', 'N4P5-Q6R7', 'S8T9-U1V2', 'W3X4-Y5Z6', 'B7C8-D9E1', 'F2G3-H4J5'] })
    }
    if (opts.pwdOk && p === '/profile/password' && method === 'PUT') return json(route, { token: 'pixel-harness-token' })
    if (opts.noAccount && (p === '/accounts' || p === '/bank-connections')) return json(route, [])
    if (p === '/auth/login' && method === 'POST') {
      if (opts.login2fa) return json(route, { twoFactorRequired: true, twoFactorToken: 'pixel-2fa-token', methods: ['totp', 'webauthn'] })
      if (opts.loginFail) return apiError(route, 401, 'auth.invalid_credentials', L.badLogin)
    }
    if (p === '/auth/setup' && method === 'POST' && opts.setupFields) return apiError(route, 400, 'setup.code_invalid', 'Der Einrichtungscode stimmt nicht.')
    if (opts.stepUp && p === '/app-settings' && method === 'PUT') return apiError(route, 403, 'auth.step_up_required', L.stepUp)
    if (opts.crash && p === '/goals' && method === 'GET') return json(route, d.goals.map((g) => ({ ...g, name: { pixel: 1 } })))
    if (opts.whatsNewAuto && p === '/whats-new') {
      const entries = [{ version: 'v2026.11.12', display: 'v2026.11.12', channel: 'release', platforms: '', content: { en: d.L.whatsNew, de: d.L.whatsNew } }]
      return json(route, { currentVersion: 'v2026.11.12', display: 'v2026.11.12', channel: 'release', autoOpen: true, entries })
    }
    if (opts.tanManual && /^\/bank-connections\/\d+\/sync\/demo$/.test(p)) return json(route, { status: 'TanRequired' })
    if (opts.syncError && /^\/bank-connections\/\d+\/sync\/demo$/.test(p)) {
      return json(route, { status: 'Error', error: 'Die Bank hat die Anfrage abgelehnt (9210). Fehler-ID A1B2C3D4E5' })
    }
    return route.fallback()
  })
}
