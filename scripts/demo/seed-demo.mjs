// Fills a freshly started, still empty Klarix backend with invented demo data for live demos.
//
// Everything goes through the app's public HTTP API (first-admin setup with the setup code, sign-in, step-up, users, accounts,
// categories, budgets, recurring rules, goals, debts, profile, countdown) EXCEPT the transactions: the product has no API that
// creates a booking (manual entry was removed on purpose, bookings only come from the FinTS bank sync), and without bookings
// the dashboard, charts, budgets, recurring suggestions and anomaly detection would be empty. So the bookings are written into
// the demo database file with the same columns the bank sync fills (IsBankSynced = 1, the SEPA reference fields where a bank
// delivers them); the same technique the e2e suite uses (tests/e2e/support/db.ts). This script only ever touches the demo
// data folder it is pointed at, never the normal dev data.
//
// Usage (start.ps1 -Demo calls it): node scripts/demo/seed-demo.mjs --api http://127.0.0.1:5321 --data <demo data folder>
//   [--credentials <file>] [--url https://localhost:5320]
// Exit codes: 0 filled, 10 the backend already has users (nothing done), 1 any failure.
//
// Everything is invented: names, shops, amounts, addresses (example.org), IBAN and creditor ID are the documentation examples.
// No password is stored in the source. start.ps1 hands the demo password over in the environment variable KLARIX_DEMO_PASSWORD (never on a
// command line; it is checked against the app's rules, never printed and never written to a file by this script). Without it (script run
// on its own) a random one is generated per run, printed once and written to the --credentials file.
// The demo administrator signs in as "admin" (display name Mia Berger); jonas and lena get the same password.
import { DatabaseSync } from 'node:sqlite'
import { randomInt } from 'node:crypto'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { parseArgs } from 'node:util'

const { values: args } = parseArgs({
  options: { api: { type: 'string' }, data: { type: 'string' }, credentials: { type: 'string' }, url: { type: 'string' } },
})
if (!args.api || !args.data) {
  console.error('Aufruf: node scripts/demo/seed-demo.mjs --api <Backend-URL> --data <Datenordner der Demo> [--credentials <Datei>] [--url <App-URL>]')
  process.exit(1)
}
const API = args.api.replace(/\/+$/, '')
const DATA_DIR = args.data

// ── Small helpers ──────────────────────────────────────────────────────────────

class ApiError extends Error {}

/** One API call. The CSRF header is mandatory for every non-GET call; texts come back in German. */
async function call(method, path, { token, stepUp, body } = {}) {
  const headers = { 'X-Klarix-Request': '1', Accept: 'application/json', 'Accept-Language': 'de' }
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  if (token) headers.Authorization = `Bearer ${token}`
  if (stepUp) headers['X-Klarix-StepUp'] = stepUp
  const res = await fetch(`${API}/api${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) })
  const text = await res.text()
  let json = null
  if (text) {
    try { json = JSON.parse(text) } catch { json = text }
  }
  if (!res.ok) {
    const detail = json && typeof json === 'object' ? `${json.code ?? ''} ${json.message ?? ''} ${json.errorId ? `(Fehler-ID ${json.errorId})` : ''} ${json.fields ? JSON.stringify(json.fields) : ''}` : String(json ?? '')
    throw new ApiError(`${method} /api${path} -> ${res.status} ${detail.trim()}`)
  }
  return json
}

function step(text) { console.log(`-> ${text}`) }

/** Random password: 20 characters, no look-alikes (0/O, 1/l/I), always with upper case, lower case and a digit. */
function newPassword() {
  const upper = 'ABCDEFGHJKLMNPQRSTUVWXYZ'
  const lower = 'abcdefghijkmnopqrstuvwxyz'
  const digit = '23456789'
  const all = upper + lower + digit
  const chars = [upper[randomInt(upper.length)], lower[randomInt(lower.length)], digit[randomInt(digit.length)]]
  while (chars.length < 20) chars.push(all[randomInt(all.length)])
  for (let i = chars.length - 1; i > 0; i--) {
    const j = randomInt(i + 1)
    ;[chars[i], chars[j]] = [chars[j], chars[i]]
  }
  return chars.join('')
}

// Fixed seed: the same demo every run (only the dates move with today).
function mulberry32(seed) {
  let a = seed >>> 0
  return () => {
    a = (a + 0x6d2b79f5) >>> 0
    let t = a
    t = Math.imul(t ^ (t >>> 15), t | 1)
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61)
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}
const rng = mulberry32(20261212)
const between = (lo, hi) => lo + (hi - lo) * rng()
const pick = (list) => list[Math.floor(rng() * list.length)]
const cents = (n) => Math.round(n * 100) / 100

// ── Dates relative to today ────────────────────────────────────────────────────

const today = new Date()
today.setHours(12, 0, 0, 0)
const pad = (n) => String(n).padStart(2, '0')
const isoDate = (y, m, d) => `${y}-${pad(m)}-${pad(d)}`

/** The calendar month `offset` months from the current one (0 = current, partial: only days up to today exist). */
function monthRef(offset) {
  const first = new Date(today.getFullYear(), today.getMonth() + offset, 1)
  const y = first.getFullYear()
  const m = first.getMonth() + 1
  const dim = new Date(y, m, 0).getDate()
  return { offset, y, m, dim, lastDay: offset === 0 ? today.getDate() : dim }
}

/** ISO date of a day of that month, or null when it lies in the future (the current month is only filled up to today). */
function dayOf(ref, day) {
  const d = Math.min(day, ref.dim)
  return d > ref.lastDay ? null : isoDate(ref.y, ref.m, d)
}

/** `count` random amounts that add up to exactly `total`. */
function split(total, count) {
  const weights = Array.from({ length: count }, () => between(0.35, 1.65))
  const sum = weights.reduce((a, b) => a + b, 0)
  const amounts = weights.map((w) => cents((total * w) / sum))
  amounts[count - 1] = cents(total - amounts.slice(0, -1).reduce((a, b) => a + b, 0))
  return amounts
}

/** `count` random days of the month (1..lastDay), sorted. */
function days(ref, count) {
  return Array.from({ length: count }, () => 1 + Math.floor(rng() * ref.lastDay)).sort((a, b) => a - b)
}

// ── The booking rows (written to the database file at the end) ─────────────────

const rows = []
function book(userId, accountId, date, description, amount, type, categoryId, extra = {}) {
  if (!date) return
  rows.push({ userId, accountId, date, description, amount: Number(amount).toFixed(2), type: type === 'Income' ? 0 : 1, categoryId: categoryId ?? null, notes: extra.notes ?? '', iban: extra.iban ?? null, bic: extra.bic ?? null, mref: extra.mref ?? null, cred: extra.cred ?? null, eref: extra.eref ?? null })
}

// Documentation values only (the well-known example IBAN and creditor ID); no real bank, no real account.
const EXAMPLE_IBAN = 'DE89370400440532013000'
const EXAMPLE_BIC = 'COBADEFFXXX'
const EXAMPLE_CREDITOR = 'DE98ZZZ09999999999'

// ── Main ───────────────────────────────────────────────────────────────────────

async function main() {
  const required = await call('GET', '/auth/setup-required')
  if (!required.required) {
    console.log('Die Demo hat schon Benutzer: es wird nichts gefuellt. Fuer einen frischen Stand: .\\start.ps1 -DemoNeu')
    process.exit(10)
  }

  // The setup code is a file in the data folder, readable only for the app's own user (and so for this script, which runs as the same user).
  const codeFile = join(DATA_DIR, 'setup-code.txt')
  let setupCode = ''
  for (let i = 0; i < 40 && !setupCode; i++) {
    if (existsSync(codeFile)) setupCode = readFileSync(codeFile, 'utf8').trim()
    if (!setupCode) await new Promise((r) => setTimeout(r, 500))
  }
  if (!setupCode) throw new Error(`Der Setup-Code fehlt (${codeFile}).`)

  // A password chosen by the operator (environment variable, removed from this process at once) or a random one for this run
  const chosen = process.env.KLARIX_DEMO_PASSWORD
  delete process.env.KLARIX_DEMO_PASSWORD
  const chosenByOperator = typeof chosen === 'string' && chosen.length > 0
  const password = chosenByOperator ? chosen : newPassword()
  if (chosenByOperator) {
    // The live rules of this instance (the same values the server enforces, see GET /api/auth/rules); fails before anything is created
    const rules = (await call('GET', '/auth/rules')).password
    const problems = []
    if (password.length < rules.minLength) problems.push(`mindestens ${rules.minLength} Zeichen`)
    if (password.length > rules.maxLength) problems.push(`hoechstens ${rules.maxLength} Zeichen`)
    if (rules.requireUppercase && !/\p{Lu}/u.test(password)) problems.push('mindestens ein Grossbuchstabe')
    if (rules.requireNumber && !/\p{Nd}/u.test(password)) problems.push('mindestens eine Ziffer')
    if (problems.length > 0) throw new Error(`Das gewaehlte Demo-Passwort erfuellt die Regeln der App nicht: ${problems.join(', ')}.`)
  }

  step('Erster Administrator (Mia Berger) ueber den Setup-Code')
  const setup = await call('POST', '/auth/setup', { body: { username: 'admin', password, displayName: 'Mia Berger', setupCode } })
  const token = setup.token
  const miaId = setup.userId

  step('Profil und Dashboard-Einstellungen')
  await call('PUT', '/profile', { token, body: { displayName: 'Mia Berger', email: 'mia@example.org', playDashboardAnimations: true, iconPack: 'material' } })
  await call('PUT', '/dashboard/settings', { token, body: { months: 6, trendVariant: 'bar', catVariant: 'donut' } })

  step('Weitere Benutzer (Step-up mit dem Passwort)')
  const su = await call('POST', '/auth/step-up', { token, body: { password } })
  const stepUp = su.stepUpToken
  // MustChangePassword false: the demo is clicked through at once, nobody should be sent to a password change first.
  const jonas = await call('POST', '/users', { token, stepUp, body: { username: 'jonas', password, displayName: 'Jonas Weber', email: '', role: 'Benutzer', mustChangePassword: false } })
  await call('POST', '/users', { token, stepUp, body: { username: 'lena', password, displayName: 'Lena Roth', email: 'lena@example.org', role: 'Benutzer', mustChangePassword: false } })

  // Countdown on the dashboard (next Christmas Eve and New Year, relative to today)
  const nextYear = today.getMonth() === 11 && today.getDate() > 24 ? today.getFullYear() + 1 : today.getFullYear()
  const countdown = JSON.stringify([
    { date: `${nextYear}-12-24`, time: '18:00', title: 'Weihnachten', note: 'Bis dahin sind es noch ein paar Tage.' },
    { date: `${nextYear + 1}-01-01`, time: '00:00', title: 'Neujahr', note: '' },
  ])
  await call('PUT', `/users/${miaId}`, { token, stepUp, body: { displayName: 'Mia Berger', email: 'mia@example.org', role: 'Administrator', mustChangePassword: false, countdownEnabled: true, countdownItemsJson: countdown } })
  await call('PUT', `/users/${jonas.id}`, { token, stepUp, body: { displayName: 'Jonas Weber', email: '', role: 'Benutzer', mustChangePassword: false, countdownEnabled: false, countdownItemsJson: null } })

  step('Konten')
  // The opening balance is set at the end, once the bookings are known, so the shown balance is a round, plausible figure.
  const giro = await call('POST', '/accounts', { token, body: { name: 'Girokonto', type: 'Girokonto', color: '#2563eb', isDefault: true, currentBalance: 0 } })
  const tages = await call('POST', '/accounts', { token, body: { name: 'Tagesgeld', type: 'Tagesgeld', color: '#15803d', isDefault: false, currentBalance: 0 } })

  step('Kategorien (die Standardkategorien des ersten Administrators plus Unterkategorien)')
  const makeCategory = (name, color, icon, parentCategoryId = null) => call('POST', '/categories', { token, body: { name, color, icon, parentCategoryId } })
  const byName = {}
  for (const c of await call('GET', '/categories', { token })) byName[c.name] = c.id
  const sub = async (name, color, icon, parentName) => { byName[name] = (await makeCategory(name, color, icon, byName[parentName])).id }
  await sub('Streaming', '#ec4899', 'tv', 'Unterhaltung')
  await sub('Kino', '#be185d', 'movie', 'Unterhaltung')
  await sub('Strom & Gas', '#6d28d9', 'bolt', 'Wohnen')
  await sub('Internet & Telefon', '#8b5cf6', 'wifi', 'Wohnen')
  for (const [name, color, icon] of [['Versicherungen', '#0891b2', 'shield'], ['Sparen', '#15803d', 'savings'], ['Reisen', '#0ea5e9', 'beach_access'], ['Kredite', '#be123c', 'account_balance']]) {
    byName[name] = (await makeCategory(name, color, icon)).id
  }
  const cat = (name) => {
    if (!byName[name]) throw new Error(`Kategorie fehlt: ${name}`)
    return byName[name]
  }

  // ── Mia's bookings: six full months plus the current one up to today ──
  step('Buchungen erzeugen (6 Monate bis heute)')
  const GIRO = giro.id
  const TAGES = tages.id
  const groceryTotals = { '-6': 352.4, '-5': 391.15, '-4': 368.8, '-3': 405.6, '-2': 379.25, '-1': 361.9 }
  const months = [-6, -5, -4, -3, -2, -1, 0].map(monthRef)
  for (const ref of months) {
    const o = ref.offset
    // Fixed monthly items. References (mandate, creditor ID) are what a bank delivers for direct debits; they let the app
    // recognise a booking even when its amount changes (the streaming price rise below).
    book(miaId, GIRO, dayOf(ref, 2), 'Gehalt Beispiel GmbH', 3250, 'Income', cat('Gehalt'), { iban: EXAMPLE_IBAN, bic: EXAMPLE_BIC })
    book(miaId, GIRO, dayOf(ref, 1), 'Hausverwaltung Muster GmbH', 980, 'Expense', cat('Wohnen'), { iban: EXAMPLE_IBAN, bic: EXAMPLE_BIC, mref: 'MIETE-2026-001', notes: 'Miete Wohnung' })
    book(miaId, GIRO, dayOf(ref, 5), 'Stadtwerke Beispielstadt', 54, 'Expense', cat('Strom & Gas'), { iban: EXAMPLE_IBAN, mref: 'STROM-2026-017', cred: EXAMPLE_CREDITOR })
    book(miaId, GIRO, dayOf(ref, 12), 'Netzwerk Telekom Muster', 34.99, 'Expense', cat('Internet & Telefon'), { iban: EXAMPLE_IBAN, mref: 'NET-2026-233', cred: EXAMPLE_CREDITOR })
    // Price rise: 12.99 until two months ago, 17.99 since (anomaly "subscription became more expensive")
    book(miaId, GIRO, dayOf(ref, 4), 'StreamBox Abo', o <= -2 ? 12.99 : 17.99, 'Expense', cat('Streaming'), { iban: EXAMPLE_IBAN, mref: 'STREAM-2026-042', cred: EXAMPLE_CREDITOR })
    book(miaId, GIRO, dayOf(ref, 6), 'FitLife Studio Muster', 29.9, 'Expense', cat('Unterhaltung'), { iban: EXAMPLE_IBAN, mref: 'FIT-2026-310', cred: EXAMPLE_CREDITOR })
    // Not recorded as recurring on purpose: the app suggests them ("recurring suggestions")
    book(miaId, GIRO, dayOf(ref, 8), 'Digitalzeitung Beispiel', 9.99, 'Expense', cat('Unterhaltung'), { iban: EXAMPLE_IBAN, mref: 'ZEIT-2026-908', cred: EXAMPLE_CREDITOR })
    book(miaId, GIRO, dayOf(ref, 3), 'Haftpflicht Beispiel Versicherung', 14.5, 'Expense', cat('Versicherungen'), { iban: EXAMPLE_IBAN, mref: 'VERS-2026-554', cred: EXAMPLE_CREDITOR })
    book(miaId, GIRO, dayOf(ref, 3), 'Beispielbank Kreditrate', 280, 'Expense', cat('Kredite'), { iban: EXAMPLE_IBAN, mref: 'KREDIT-2024-007', notes: 'Autokredit' })
    book(miaId, GIRO, dayOf(ref, 10), 'Möbelhaus Muster Rate', 125, 'Expense', cat('Kredite'), { iban: EXAMPLE_IBAN, mref: 'SOFA-2025-021', notes: 'Ratenkauf Sofa' })
    book(miaId, GIRO, dayOf(ref, 26), 'Dauerauftrag Tagesgeld', 650, 'Expense', cat('Sparen'))
    book(miaId, TAGES, dayOf(ref, 26), 'Dauerauftrag von Girokonto', 650, 'Income', cat('Sparen'))
    book(miaId, TAGES, dayOf(ref, 28), 'Zinsgutschrift Beispielbank', cents(between(7.2, 11.4)), 'Income', cat('Sonstiges'))

    // Freelance invoices: irregular
    if (rng() < 0.7) book(miaId, GIRO, dayOf(ref, 6 + Math.floor(rng() * 18)), `Rechnung Webdesign ${pick(['Studio Nord', 'Café Sonnenschein', 'Gärtnerei Grün', 'Tischlerei Holz'])}`, cents(between(280, 640)), 'Income', cat('Freelance'))

    // Groceries: about the same total every month; the current month is a clear outlier (anomaly "category spike")
    const shops = ['Supermarkt Frisch', 'Bio-Markt Grün', 'Bäckerei Korn', 'Wochenmarkt Beispielstadt', 'Discounter Preiswert']
    const total = o === 0 ? 560 : groceryTotals[String(o)]
    const count = o === 0 ? Math.min(8, Math.max(2, ref.lastDay)) : 11 + Math.floor(rng() * 4)
    const spent = split(total, count)
    days(ref, count).forEach((day, i) => book(miaId, GIRO, dayOf(ref, day), pick(shops), spent[i], 'Expense', cat('Lebensmittel')))

    // Restaurants, fuel, small things
    const restaurantDays = days(ref, o === 0 ? Math.max(1, Math.min(3, ref.lastDay)) : 3 + Math.floor(rng() * 3))
    restaurantDays.forEach((day) => book(miaId, GIRO, dayOf(ref, day), pick(['Pizzeria Bella Beispiel', 'Café Sonnenschein', 'Burgerwerkstatt', 'Sushi Haus Muster']), cents(between(14, 52)), 'Expense', cat('Restaurant')))
    days(ref, o === 0 ? Math.min(1, ref.lastDay) : 2).forEach((day) => book(miaId, GIRO, dayOf(ref, day), 'Tankstelle Nord', cents(between(52, 78)), 'Expense', cat('Transport')))
    if (rng() < 0.6) book(miaId, GIRO, dayOf(ref, 1 + Math.floor(rng() * 27)), 'Kino Lichtspiele', cents(between(18.5, 31)), 'Expense', cat('Kino'))
    if (rng() < 0.6) book(miaId, GIRO, dayOf(ref, 1 + Math.floor(rng() * 27)), 'Apotheke am Markt', cents(between(7, 32)), 'Expense', cat('Gesundheit'))
    book(miaId, GIRO, dayOf(ref, 1 + Math.floor(rng() * 27)), pick(['Drogerie Sauber', 'Buchhandlung Lesezeit', 'Blumenladen Rose']), cents(between(12, 45)), 'Expense', cat('Sonstiges'))
  }
  // One-off items: summer holiday, car repair
  const monthAt = (offset) => monthRef(offset)
  book(miaId, GIRO, dayOf(monthAt(-4), 8), 'Reisebüro Sonnenreisen', 1180, 'Expense', cat('Reisen'), { notes: 'Urlaub Portugal' })
  book(miaId, GIRO, dayOf(monthAt(-4), 20), 'Mietwagen Lissabon', 240, 'Expense', cat('Reisen'))
  book(miaId, GIRO, dayOf(monthAt(-2), 14), 'Autowerkstatt Meyer', 486.4, 'Expense', cat('Transport'), { notes: 'Inspektion und Bremsen' })
  book(miaId, GIRO, dayOf(monthAt(-1), 18), 'Elektromarkt Technikwelt', 129, 'Expense', cat('Sonstiges'), { notes: 'Kopfhörer' })
  // Two recent bookings without a category (the app's fallback "Keine Kategorie"): something to sort in live
  const uncategorised = [['Kiosk am Bahnhof', 4.3], ['Online-Shop Kleinkram 4711', 18.9]]

  // ── Jonas: a small own data set (shows that every user sees only their own data) ──
  step('Zweiter Benutzer (Jonas): eigenes Konto, Ziel und Buchungen')
  const jonasLogin = await call('POST', '/auth/login', { body: { username: 'jonas', password } })
  const jToken = jonasLogin.token
  const jGiro = await call('POST', '/accounts', { token: jToken, body: { name: 'Girokonto', type: 'Girokonto', color: '#d97706', isDefault: true, currentBalance: 0 } })
  const jCats = {}
  for (const c of await call('GET', '/categories', { token: jToken })) jCats[c.name] = c.id
  for (const ref of [-4, -3, -2, -1, 0].map(monthRef)) {
    book(jonas.id, jGiro.id, dayOf(ref, 28), 'Muster Logistik GmbH', 2140, 'Income', jCats.Gehalt)
    book(jonas.id, jGiro.id, dayOf(ref, 1), 'WG Miete Beispielstraße', 420, 'Expense', jCats.Wohnen)
    book(jonas.id, jGiro.id, dayOf(ref, 6), 'Mobilfunk Beispiel', 19.99, 'Expense', jCats['Internet & Telefon'])
    book(jonas.id, jGiro.id, dayOf(ref, 22), 'MusicBox Abo', 7.99, 'Expense', jCats.Streaming)
    const spent = split(ref.offset === 0 ? 70 : 210, 5)
    days(ref, 5).forEach((day, i) => book(jonas.id, jGiro.id, dayOf(ref, day), pick(['Supermarkt Frisch', 'Discounter Preiswert', 'Bäckerei Korn']), spent[i], 'Expense', jCats.Lebensmittel))
    if (ref.offset !== 0) book(jonas.id, jGiro.id, dayOf(ref, 15 + Math.floor(rng() * 10)), 'Tankstelle Nord', cents(between(38, 55)), 'Expense', jCats.Transport)
  }
  await call('POST', '/goals', { token: jToken, body: { name: 'Neues Fahrrad', targetAmount: 900, currentAmount: 340, deadline: `${nextYear + 1}-04-30T00:00:00`, color: '#d97706', icon: 'savings', notes: '', accountId: jGiro.id } })

  // ── Write the bookings into the demo database (the one step outside the API, see the header) ──
  step(`${rows.length} Buchungen in die Demo-Datenbank schreiben (ausserhalb der API, siehe Kopfkommentar)`)
  const unbekannt = {}
  const db = new DatabaseSync(join(DATA_DIR, 'klarix.db'), { timeout: 30_000 })
  try {
    for (const userId of [miaId, jonas.id]) {
      const r = db.prepare('select "Id" from "Categories" where "UserId" = ? and "Name" = ?').get(userId, 'Keine Kategorie')
      unbekannt[userId] = r?.Id ?? null
    }
    const recentDays = [0, 1]
    uncategorised.forEach(([description, amount], i) => {
      const d = new Date(today)
      d.setDate(d.getDate() - recentDays[i])
      book(miaId, GIRO, isoDate(d.getFullYear(), d.getMonth() + 1, d.getDate()), description, amount, 'Expense', unbekannt[miaId])
    })
    const insert = db.prepare(`insert into "Transactions"
      ("UserId","AccountId","Amount","Description","Date","Type","Notes","CategoryId","IsBankSynced","IsPending","RecipientIban","RecipientBic","MandateReference","CreditorId","EndToEndReference")
      values (?,?,?,?,?,?,?,?,1,0,?,?,?,?,?)`)
    db.exec('begin immediate')
    try {
      for (const r of rows) insert.run(r.userId, r.accountId, r.amount, r.description, `${r.date} 12:00:00`, r.type, r.notes, r.categoryId, r.iban, r.bic, r.mref, r.cred, r.eref)
      db.exec('commit')
    } catch (error) {
      db.exec('rollback')
      throw error
    }
  } finally {
    db.close()
  }

  // ── Opening balances so the shown balances are plausible (balance = opening balance + income - expenses) ──
  step('Anfangssalden setzen (Kontostand Girokonto etwa 3.790 EUR, Tagesgeld etwa 6.215 EUR)')
  const targets = [[token, GIRO, 3790.12], [token, TAGES, 6215.4], [jToken, jGiro.id, 1204.55]]
  const summaries = new Map()
  for (const t of [token, jToken]) summaries.set(t, await call('GET', '/accounts', { token: t }))
  for (const [t, id, target] of targets) {
    const s = summaries.get(t).find((x) => x.account.id === id)
    await call('PATCH', `/accounts/${id}/balance`, { token: t, body: { balance: cents(target - s.balance) } })
  }

  // ── Transactions exist now: everything that points at them ──
  step('Wiederkehrende Buchungen (aus den Quellbuchungen, wie "Als wiederkehrend markieren")')
  const all = await call('GET', '/transactions', { token })
  const earliest = (description) => all.filter((t) => t.description === description).sort((a, b) => a.date.localeCompare(b.date))[0]
  const recurring = [
    ['Gehalt Beispiel GmbH', 3250, 'Income', 'Gehalt', GIRO, 2],
    ['Hausverwaltung Muster GmbH', 980, 'Expense', 'Wohnen', GIRO, 1],
    ['Stadtwerke Beispielstadt', 54, 'Expense', 'Strom & Gas', GIRO, 5],
    ['Netzwerk Telekom Muster', 34.99, 'Expense', 'Internet & Telefon', GIRO, 12],
    // The oldest booking (12.99) is the source: later bookings of 17.99 carry the same mandate and are recognised as a price rise
    ['StreamBox Abo', 12.99, 'Expense', 'Streaming', GIRO, 4],
    ['FitLife Studio Muster', 29.9, 'Expense', 'Unterhaltung', GIRO, 6],
    ['Beispielbank Kreditrate', 280, 'Expense', 'Kredite', GIRO, 3],
    ['Möbelhaus Muster Rate', 125, 'Expense', 'Kredite', GIRO, 10],
    ['Dauerauftrag Tagesgeld', 650, 'Expense', 'Sparen', GIRO, 26],
  ]
  for (const [description, amount, type, category, accountId, dayOfMonth] of recurring) {
    const source = earliest(description)
    await call('POST', '/recurring-transactions', { token, body: { description, amount, type, categoryId: cat(category), accountId, dayOfMonth, endDate: null, sourceTransactionId: source?.id ?? null } })
  }

  step('Budgets (Oberkategorien, alle sieben Monate)')
  const budgets = [['Lebensmittel', 400], ['Restaurant', 120], ['Transport', 160], ['Unterhaltung', 80], ['Gesundheit', 40], ['Sonstiges', 80]]
  for (const ref of months) {
    for (const [name, planned] of budgets) await call('PUT', '/budgets', { token, body: { categoryId: cat(name), plannedAmount: planned, month: ref.m, year: ref.y } })
  }

  step('Sparziele')
  const goals = [
    ['Urlaub Portugal 2027', 3000, 1860, '2027-06-30', 'flight', '#2563eb', '', TAGES],
    ['Notgroschen', 6000, 3850, '2027-12-31', 'savings', '#15803d', 'Drei Monatsgehälter', TAGES],
    ['Neuer Laptop', 1200, 1200, '2026-10-01', 'laptop', '#7c3aed', '', null],
  ]
  for (const [name, targetAmount, currentAmount, deadline, icon, color, notes, accountId] of goals)
    await call('POST', '/goals', { token, body: { name, targetAmount, currentAmount, deadline: `${deadline}T00:00:00`, color, icon, notes, accountId } })

  step('Schulden und Kreditgeber')
  const bank = await call('POST', '/lenders', { token, body: { name: 'Beispielbank', icon: 'account_balance', color: '#be123c' } })
  const car = await call('POST', '/lenders', { token, body: { name: 'Autohaus Muster', icon: 'account_balance', color: '#0369a1' } })
  await call('POST', '/debts', { token, body: { name: 'Autokredit', originalAmount: 12000, remainingAmount: 7430, interestRate: 3.9, introInterestRate: null, introMonths: null, monthlyPayment: 280, startDate: '2024-07-01', notes: null, color: '#be123c', lenderId: bank.id, accountId: GIRO } })
  await call('POST', '/debts', { token, body: { name: 'Ratenkauf Sofa', originalAmount: 1500, remainingAmount: 620, interestRate: 0, introInterestRate: null, introMonths: null, monthlyPayment: 125, startDate: '2025-10-01', notes: null, color: '#d97706', lenderId: car.id, accountId: null } })

  // ── Credentials ──
  const url = args.url ?? 'https://localhost:5320'
  // A password handed over by start.ps1 is neither printed nor written here (start.ps1 keeps it in its own git-ignored file)
  const text = [
    'Klarix Demo-Zugang (alle Daten erfunden)',
    `Adresse:   ${url}`,
    'Benutzer:  admin (Administrator, Mia Berger) - weitere: jonas, lena (Benutzer)',
    chosenByOperator ? 'Passwort:  das fuer die Demo hinterlegte (gilt fuer alle drei Benutzer)' : `Passwort:  ${password}`,
    '',
  ].join('\n')
  if (args.credentials && !chosenByOperator) writeFileSync(args.credentials, text, 'utf8')
  console.log('')
  console.log(`Demo gefuellt: ${rows.length} Buchungen, 2 Konten (+1 von Jonas), 3 Benutzer.`)
  console.log(text)
  if (args.credentials && !chosenByOperator) console.log(`(Dieselben Zugangsdaten stehen in ${args.credentials}; der Ordner ist nicht im Repository.)`)
}

main().catch((error) => {
  console.error(`Fehler beim Fuellen der Demo: ${error.message}`)
  process.exit(1)
})
