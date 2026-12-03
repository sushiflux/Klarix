// Made-up demo data and an API mock for the manual's screenshots (capture-screenshots.mjs). Nothing here is real: names, banks,
// IBANs and amounts are invented. The text values follow the manual's language (German UI for the German manual, English UI for the
// English one). Every call under /api is answered by page.route, so the built app runs without a server or a database.

export const NOW = '2026-11-26T10:00:00'

const T = {
  de: {
    person: 'Mia Berger',
    cats: { food: 'Lebensmittel', home: 'Wohnen', mobility: 'Mobilität', leisure: 'Freizeit', income: 'Einkommen', streaming: 'Streaming', cinema: 'Kino', health: 'Gesundheit', other: 'Sonstiges' },
    acc: { main: 'Girokonto', savings: 'Tagesgeld' },
    pm: ['Girocard', 'Kreditkarte', 'PayPal'],
    lender: ['Beispielbank', 'Autohaus Muster'],
    tx: [
      ['Gehalt November', 3250, 'Income', 'income', 1, '2026-11-25', false],
      ['Supermarkt Frisch', 68.42, 'Expense', 'food', 1, '2026-11-26', true],
      ['Miete Wohnung', 980, 'Expense', 'home', 1, '2026-11-01', false],
      ['Streaming-Abo', 17.99, 'Expense', 'streaming', 1, '2026-11-24', false],
      ['Tankstelle Nord', 72.15, 'Expense', 'mobility', 1, '2026-11-22', false],
      ['Rechnung Webdesign', 350, 'Income', 'income', 1, '2026-11-10', false],
      ['Bio-Markt Grün', 41.8, 'Expense', 'food', 1, '2026-11-18', false],
      ['Kino Lichtspiele', 24, 'Expense', 'cinema', 1, '2026-11-15', false],
      ['Zinsen Tagesgeld', 8.3, 'Income', 'income', 2, '2026-11-02', false],
      ['Apotheke am Markt', 23.6, 'Expense', 'health', 1, '2026-11-12', false],
      ['Stadtwerke Strom', 54, 'Expense', 'home', 1, '2026-11-05', false],
      ['Bäckerei Korn', 9.4, 'Expense', 'food', 1, '2026-11-26', true],
    ],
    recurring: [['Miete Wohnung', 980, 'Expense', 'home', 1, 1], ['Gehalt', 3250, 'Income', 'income', 1, 25], ['Streaming-Abo', 17.99, 'Expense', 'streaming', 1, 24], ['Stadtwerke Strom', 54, 'Expense', 'home', 1, 5], ['Fitnessstudio', 29.9, 'Expense', 'leisure', 1, 15]],
    goals: [['Urlaub Portugal 2027', 3000, 1860, '2027-06-30', 'flight', '#2563eb', ''], ['Notgroschen', 6000, 3850, '2027-12-31', 'savings', '#15803d', 'Drei Monatsgehälter'], ['Neuer Laptop', 1200, 1200, '2026-10-01', 'laptop', '#7c3aed', '']],
    debts: [['Autokredit', 12000, 7430, 3.9, 280, '2024-07-01', '#be123c', 1], ['Ratenkauf Sofa', 1500, 620, 0, 125, '2025-10-01', '#d97706', null]],
    anomalies: [
      { type: 'CategorySpike', kind: 'category_spike_up', title: 'x', description: 'x', oldAmount: 245.8, newAmount: 412.5, categoryId: 1, detectedAt: '2026-11-20T00:00:00', categoryName: 'Lebensmittel', percent: 67.8, historyMonths: 6, period: '2026-11' },
      { type: 'SubscriptionPriceIncrease', kind: 'subscription_price_increase', title: 'x', description: 'x', oldAmount: 12.99, newAmount: 17.99, categoryId: 41, detectedAt: '2026-11-18T00:00:00', subscriptionName: 'Streaming-Abo', percent: 38.5 },
      { type: 'CategorySpike', kind: 'category_spike_down', title: 'x', description: 'x', oldAmount: 120, newAmount: 48, categoryId: 4, detectedAt: '2026-11-12T00:00:00', categoryName: 'Freizeit', percent: -60, historyMonths: 6, period: '2026-11' },
    ],
    months: ['Jun', 'Jul', 'Aug', 'Sep', 'Okt', 'Nov'],
    countdown: [{ date: '2026-12-24', time: '18:00', title: 'Weihnachten', note: 'Bis dahin sind es noch ein paar Tage.' }, { date: '2027-01-01', time: '00:00', title: 'Neujahr', note: '' }],
    users: [['mia', 'Mia Berger', 'mia@example.org', 'Administrator'], ['jonas', 'Jonas Weber', '', 'Benutzer'], ['lena', 'Lena Roth', 'lena@example.org', 'Benutzer']],
    log: [
      ['mia', 'LoginSuccess', 'Auth', '2026-11-26T08:02:00Z', '', '', '192.0.2.10'],
      ['mia', 'UserCreated', 'Admin', '2026-11-25T17:40:00Z', 'Lena Roth', '', '192.0.2.10'],
      ['jonas', 'LoginFailed', 'Auth', '2026-11-25T12:11:00Z', '', '', '192.0.2.44'],
      ['jonas', 'LoginSuccess', 'Auth', '2026-11-25T12:12:00Z', '', '', '192.0.2.44'],
      ['mia', 'SettingsSaved', 'Admin', '2026-11-24T19:05:00Z', '', 'Wartungsmodus, Ankündigung', '192.0.2.10'],
      ['jonas', 'GoalCreated', 'Data', '2026-11-24T18:30:00Z', '', '', '192.0.2.44'],
      ['mia', 'PasskeyAdded', 'Auth', '2026-11-23T09:15:00Z', '', '', '192.0.2.10'],
    ],
    whatsNew: {
      areas: [{ name: 'Dashboard', isGeneral: false, lines: [{ category: 'new', emoji: '✨', text: 'Das Design „Leicht“ steht zur Wahl.', maintenance: false }, { category: 'change', emoji: '🔄', text: 'Die Diagramme laufen jetzt mit Apache ECharts.', maintenance: false }] }],
      adminAreas: [{ name: 'Einrichtung', isGeneral: false, lines: [{ category: 'security', emoji: '🔒', text: 'Hinter einem Reverse Proxy müssen erlaubte Hostnamen gesetzt sein.', maintenance: false }] }],
    },
    notes: 'Notiz',
  },
  en: {
    person: 'Mia Berger',
    cats: { food: 'Groceries', home: 'Housing', mobility: 'Transport', leisure: 'Leisure', income: 'Income', streaming: 'Streaming', cinema: 'Cinema', health: 'Health', other: 'Other' },
    acc: { main: 'Checking account', savings: 'Savings' },
    pm: ['Debit card', 'Credit card', 'PayPal'],
    lender: ['Example Bank', 'Muster Motors'],
    tx: [
      ['Salary November', 3250, 'Income', 'income', 1, '2026-11-25', false],
      ['Fresh Market', 68.42, 'Expense', 'food', 1, '2026-11-26', true],
      ['Rent apartment', 980, 'Expense', 'home', 1, '2026-11-01', false],
      ['Streaming subscription', 17.99, 'Expense', 'streaming', 1, '2026-11-24', false],
      ['North Gas Station', 72.15, 'Expense', 'mobility', 1, '2026-11-22', false],
      ['Invoice web design', 350, 'Income', 'income', 1, '2026-11-10', false],
      ['Organic Market', 41.8, 'Expense', 'food', 1, '2026-11-18', false],
      ['Cinema Lights', 24, 'Expense', 'cinema', 1, '2026-11-15', false],
      ['Savings interest', 8.3, 'Income', 'income', 2, '2026-11-02', false],
      ['Pharmacy at the market', 23.6, 'Expense', 'health', 1, '2026-11-12', false],
      ['City utilities electricity', 54, 'Expense', 'home', 1, '2026-11-05', false],
      ['Corn Bakery', 9.4, 'Expense', 'food', 1, '2026-11-26', true],
    ],
    recurring: [['Rent apartment', 980, 'Expense', 'home', 1, 1], ['Salary', 3250, 'Income', 'income', 1, 25], ['Streaming subscription', 17.99, 'Expense', 'streaming', 1, 24], ['City utilities electricity', 54, 'Expense', 'home', 1, 5], ['Gym membership', 29.9, 'Expense', 'leisure', 1, 15]],
    goals: [['Portugal holiday 2027', 3000, 1860, '2027-06-30', 'flight', '#2563eb', ''], ['Emergency fund', 6000, 3850, '2027-12-31', 'savings', '#15803d', 'Three months of salary'], ['New laptop', 1200, 1200, '2026-10-01', 'laptop', '#7c3aed', '']],
    debts: [['Car loan', 12000, 7430, 3.9, 280, '2024-07-01', '#be123c', 1], ['Sofa instalments', 1500, 620, 0, 125, '2025-10-01', '#d97706', null]],
    anomalies: [
      { type: 'CategorySpike', kind: 'category_spike_up', title: 'x', description: 'x', oldAmount: 245.8, newAmount: 412.5, categoryId: 1, detectedAt: '2026-11-20T00:00:00', categoryName: 'Groceries', percent: 67.8, historyMonths: 6, period: '2026-11' },
      { type: 'SubscriptionPriceIncrease', kind: 'subscription_price_increase', title: 'x', description: 'x', oldAmount: 12.99, newAmount: 17.99, categoryId: 41, detectedAt: '2026-11-18T00:00:00', subscriptionName: 'Streaming subscription', percent: 38.5 },
      { type: 'CategorySpike', kind: 'category_spike_down', title: 'x', description: 'x', oldAmount: 120, newAmount: 48, categoryId: 4, detectedAt: '2026-11-12T00:00:00', categoryName: 'Leisure', percent: -60, historyMonths: 6, period: '2026-11' },
    ],
    months: ['Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov'],
    countdown: [{ date: '2026-12-24', time: '18:00', title: 'Christmas', note: 'A few more days to go.' }, { date: '2027-01-01', time: '00:00', title: 'New Year', note: '' }],
    users: [['mia', 'Mia Berger', 'mia@example.org', 'Administrator'], ['jonas', 'Jonas Weber', '', 'Benutzer'], ['lena', 'Lena Roth', 'lena@example.org', 'Benutzer']],
    log: [
      ['mia', 'LoginSuccess', 'Auth', '2026-11-26T08:02:00Z', '', '', '192.0.2.10'],
      ['mia', 'UserCreated', 'Admin', '2026-11-25T17:40:00Z', 'Lena Roth', '', '192.0.2.10'],
      ['jonas', 'LoginFailed', 'Auth', '2026-11-25T12:11:00Z', '', '', '192.0.2.44'],
      ['jonas', 'LoginSuccess', 'Auth', '2026-11-25T12:12:00Z', '', '', '192.0.2.44'],
      ['mia', 'SettingsSaved', 'Admin', '2026-11-24T19:05:00Z', '', 'Maintenance mode, announcement', '192.0.2.10'],
      ['jonas', 'GoalCreated', 'Data', '2026-11-24T18:30:00Z', '', '', '192.0.2.44'],
      ['mia', 'PasskeyAdded', 'Auth', '2026-11-23T09:15:00Z', '', '', '192.0.2.10'],
    ],
    whatsNew: {
      areas: [{ name: 'Dashboard', isGeneral: false, lines: [{ category: 'new', emoji: '✨', text: 'The design "Light" can be selected.', maintenance: false }, { category: 'change', emoji: '🔄', text: 'The charts now run on Apache ECharts.', maintenance: false }] }],
      adminAreas: [{ name: 'Setup', isGeneral: false, lines: [{ category: 'security', emoji: '🔒', text: 'Behind a reverse proxy, allowed host names must be set.', maintenance: false }] }],
    },
    notes: 'Note',
  },
}

export const VERSION = { version: 'v2026.11.12', releaseVersion: 'v2026.11.12', channel: 'release', display: 'v2026.11.12' }
// The Windows program: the server edition's answer plus the edition; passkeys are not available there
export const VERSION_DESKTOP = { ...VERSION, edition: 'desktop', passkeys: false }
// Made-up Windows account for the program's folders (the demo person's first name, nothing real)
// Joined from its parts so the repository holds no literal Windows profile path
export const DESKTOP_DATA = ['C:', 'Users', 'Mia', 'AppData', 'Local', 'SushiFlux', 'Klarix'].join('\\')

// ── The update display ────────────────────────────────────────────────────────
// The screenshots come from a production build, where the dev-only "?updateDemo=" switch does not exist, so the update states are made
// by answering GET /api/updates (and /updates/run) in the shape of frontend/src/api/updates.ts.
// Everything is invented: versions, run id, error id, file name, times (relative to NOW).
//   keys: up-to-date | available | manual | denied | installing | rolled-back
//   up-to-date  the installed version is the newest one (Docker Compose with a ready updater)
//   available   a newer version is on offer, one click possible
//   manual      Docker Compose without an updater: the steps are shown by hand
//   denied      the updater runs, but the app may not read its exchange folder (different PUID or PGID)
//   installing  a run is going on (step "Image laden")
//   rolled-back the run failed after the start, the old version and its data are back

const NEW_VERSION = 'v2026.11.13'
const OLD_VERSION = VERSION.version
const RUN_ID = '3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11'
const BACKUP_FILE = 'klarix-2026.11.12-to-2026.11.13-20261126-094512.db'
const iso = (minutesAgo) => new Date(new Date(NOW).getTime() - minutesAgo * 60_000).toISOString()

const line = (category, text) => ({ category, emoji: '', text, maintenance: false })
const UPDATE_TEXT = {
  de: {
    areas: [
      { name: 'Transaktionen', isGeneral: false, lines: [line('new', 'Die Liste lässt sich nach Betrag sortieren.'), line('fix', 'Die Suche findet auch Teile von Wörtern.')] },
      { name: 'Anmeldung und Konto', isGeneral: false, lines: [line('security', 'Nach einer Passwortänderung enden alle anderen Sitzungen sofort.')] },
    ],
    timeout: 'Die neue Version war nach 300 Sekunden nicht gesund. Die alte Version und ihre Daten wurden wiederhergestellt.',
    log: 'Schritt 1/9 preflight: ok\nSchritt 3/9 pull: ghcr.io/sushiflux/klarix:latest geladen\nSchritt 5/9 backup: ' + BACKUP_FILE + '\nSchritt 7/9 start_app: neue Version gestartet\nSchritt 8/9 health: keine gesunde Antwort nach 300 s\nRücksetzen: Datenbank und altes Image wiederhergestellt',
  },
  en: {
    areas: [
      { name: 'Transactions', isGeneral: false, lines: [line('new', 'The list can be sorted by amount.'), line('fix', 'The search also finds parts of words.')] },
      { name: 'Sign-in and account', isGeneral: false, lines: [line('security', 'After a password change all other sessions end at once.')] },
    ],
    timeout: 'The new version was not healthy after 300 seconds. The old version and its data were restored.',
    log: 'Step 1/9 preflight: ok\nStep 3/9 pull: ghcr.io/sushiflux/klarix:latest pulled\nStep 5/9 backup: ' + BACKUP_FILE + '\nStep 7/9 start_app: new version started\nStep 8/9 health: no healthy answer after 300 s\nRollback: database and old image restored',
  },
}

const steps = (spec) => {
  let t = 3
  return Object.entries(spec).map(([id, state]) => {
    const startedAt = iso(t)
    t -= 0.3
    return { id, state, startedAt, ...(state === 'done' || state === 'failed' ? { endedAt: iso(t) } : {}) }
  })
}

const FORWARD_DONE = { preflight: 'done', fetch_list: 'done', pull: 'done', stop_app: 'done', backup: 'done', backup_verify: 'done', start_app: 'done' }

const runOf = (lang, key) => {
  const base = { runId: RUN_ID, fromVersion: OLD_VERSION, targetVersion: NEW_VERSION, startedAt: iso(3), updatedAt: iso(0.1), requestedBy: { userId: 1, userName: 'Mia Berger' } }
  if (key === 'installing') return { ...base, state: 'running', step: 'pull', stepIndex: 3, stepCount: 9, progress: 28, steps: steps({ preflight: 'done', fetch_list: 'done', pull: 'running' }) }
  if (key === 'rolled-back') {
    return { ...base, state: 'rolled_back', step: 'rollback_health', progress: 100, finishedAt: iso(0.5), migrationsRan: true, databaseRestored: true, backupFile: BACKUP_FILE,
      steps: steps({ ...FORWARD_DONE, health: 'failed', rollback_database: 'done', rollback_image: 'done', rollback_health: 'done' }),
      error: { code: 'updater.health_timeout', message: UPDATE_TEXT[lang].timeout, errorId: '9C41D0A7B2', details: UPDATE_TEXT[lang].log } }
  }
  return null
}

// The Windows program: the program downloads the package itself (state of the download in "desktop"), nothing runs in an updater.
//   keys: desktop-idle | desktop-downloading | desktop-ready | desktop-failed
const DESKTOP_TEXT = {
  de: { failed: `Das Update ${NEW_VERSION} konnte nicht geladen werden (Fehler-ID 9C41D0A7B2). Die Ursache steht in den technischen Details und im Protokoll des Programms.`, details: 'Die Verbindung zu github.com wurde unterbrochen.' },
  en: { failed: `The update ${NEW_VERSION} could not be downloaded (error ID 9C41D0A7B2). The cause is in the technical details and in the program's log.`, details: 'The connection to github.com was interrupted.' },
}
function desktopScenario(lang, k) {
  const content = { areas: UPDATE_TEXT[lang].areas, adminAreas: [] }
  const entry = { version: NEW_VERSION, display: NEW_VERSION, channel: 'release', content: { de: content, en: content } }
  const base = { version: NEW_VERSION, display: NEW_VERSION, channel: 'release', bytesTotal: 96_000_000 }
  const desktop = {
    'desktop-idle': { state: 'idle' },
    'desktop-downloading': { state: 'downloading', ...base, percent: 42 },
    'desktop-ready': { state: 'ready', ...base },
    'desktop-failed': { state: 'failed', ...base, error: { code: 'update.desktop.download_failed', message: DESKTOP_TEXT[lang].failed, errorId: '9C41D0A7B2', details: DESKTOP_TEXT[lang].details } },
  }[k]
  const status = {
    status: k === 'desktop-idle' ? 'up_to_date' : 'update_available', currentVersion: OLD_VERSION, currentDisplay: OLD_VERSION, currentChannel: 'release', checkChannel: 'release', checkFrequency: 'start',
    checking: false, checkedAt: iso(12), updateAvailable: k !== 'desktop-idle', platform: 'windows-desktop',
    ...(k === 'desktop-idle' ? {} : { latest: { tag: NEW_VERSION, version: NEW_VERSION, display: NEW_VERSION, channel: 'release', publishedAt: '2026-11-25T10:00:00Z', url: 'https://example.org/releases/' + NEW_VERSION, entries: [entry] } }),
    install: { mode: 'desktop' }, desktop,
  }
  return { status, run: null, log: '' }
}

/** The answer of GET /api/updates for one state, and the run (or null) that GET /api/updates/run answers. */
export function updateScenario(lang, key) {
  if (typeof key === 'string' && key.startsWith('desktop-')) return desktopScenario(lang, key)
  const k = key === true ? 'available' : key || 'up-to-date'
  const content = { areas: UPDATE_TEXT[lang].areas, adminAreas: [] }
  const entry = { version: NEW_VERSION, display: NEW_VERSION, channel: 'release', content: { de: content, en: content } }
  const run = runOf(lang, k)
  const ready = { present: true, version: OLD_VERSION, protocolOk: true, ready: true }
  const status = {
    status: k === 'up-to-date' ? 'up_to_date' : 'update_available', currentVersion: OLD_VERSION, currentDisplay: OLD_VERSION, currentChannel: 'release', checkChannel: 'release', checkFrequency: 'start',
    checking: false, checkedAt: iso(12), updateAvailable: k !== 'up-to-date', platform: 'docker', command: 'docker compose pull && docker compose up -d',
    image: 'ghcr.io/sushiflux/klarix', imageTag: 'latest',
    ...(k === 'up-to-date' ? {} : { latest: { tag: NEW_VERSION, version: NEW_VERSION, display: NEW_VERSION, channel: 'release', publishedAt: '2026-11-25T10:00:00Z', url: 'https://example.org/releases/' + NEW_VERSION, entries: [entry] } }),
    install: { mode: 'one_click', updater: ready, ...(run ? { run } : {}) },
  }
  if (k === 'manual') status.install = { mode: 'manual', updater: { present: false, protocolOk: false, ready: false } }
  if (k === 'denied') status.install = { mode: 'manual', updater: { present: false, protocolOk: false, ready: false, problem: 'access_denied' } }
  return { status, run, log: UPDATE_TEXT[lang].log }
}

// Messages.Auth.PasskeyOnlyUnavailable of the backend
const PASSKEY_ONLY = {
  de: 'Dieses Konto ist nur mit einem Passkey oder Sicherheitsschlüssel als zweitem Faktor geschützt. Passkeys funktionieren im Windows-Programm nicht, deshalb ist die Anmeldung hier gesperrt: Mit dem Passwort allein wäre das Konto schwächer geschützt. So geht es weiter: Melde dich dort an, wo Passkeys funktionieren (zum Beispiel im Browser auf dem Server), und richte unter Profil zusätzlich eine Authenticator-App ein. Oder bitte einen Administrator, die Zwei-Faktor-Anmeldung dieses Kontos zurückzusetzen.',
  en: 'This account is protected only by a passkey or security key as its second factor. Passkeys do not work in the Windows program, so signing in here is blocked: with the password alone the account would be less protected. How to continue: sign in where passkeys work (for example in the browser on the server), and also set up an authenticator app under Profile. Or ask an administrator to reset the two-factor sign-in of this account.',
}

const RULES = {
  password: { minLength: 8, maxLength: 128, requireUppercase: false, requireNumber: false },
  username: { minLength: 3, maxLength: 64, pattern: '^[\\p{L}\\p{N}._@-]{1,64}$', patternFlags: 'u', patternMessage: 'x' },
  displayName: { maxLength: 100 }, email: { maxLength: 254 }, name: { maxLength: 200 }, text: { maxLength: 2000 }, maxIdsPerRequest: 1000,
}

export function build(lang) {
  const L = T[lang]
  const catList = [
    { id: 1, userId: 1, name: L.cats.food, color: '#16a34a', icon: 'shopping_cart', isDefault: true, parentCategoryId: null },
    { id: 2, userId: 1, name: L.cats.home, color: '#6366f1', icon: 'home', isDefault: true, parentCategoryId: null },
    { id: 3, userId: 1, name: L.cats.mobility, color: '#d97706', icon: 'directions_car', isDefault: true, parentCategoryId: null },
    { id: 4, userId: 1, name: L.cats.leisure, color: '#ec4899', icon: 'sports_esports', isDefault: true, parentCategoryId: null },
    { id: 5, userId: 1, name: L.cats.income, color: '#0891b2', icon: 'work', isDefault: true, parentCategoryId: null },
    { id: 6, userId: 1, name: L.cats.health, color: '#dc2626', icon: 'local_hospital', isDefault: false, parentCategoryId: null },
    { id: 41, userId: 1, name: L.cats.streaming, color: '#ec4899', icon: 'tv', isDefault: false, parentCategoryId: 4 },
    { id: 42, userId: 1, name: L.cats.cinema, color: '#be185d', icon: 'movie', isDefault: false, parentCategoryId: 4 },
  ]
  const catKey = { food: 1, home: 2, mobility: 3, leisure: 4, income: 5, health: 6, streaming: 41, cinema: 42 }
  const catOf = (id) => { const c = catList.find((x) => x.id === id); return c && { id: c.id, name: c.name, color: c.color, icon: c.icon, isDefault: c.isDefault } }
  const accounts = [
    { account: { id: 1, userId: 1, name: L.acc.main, type: 'Girokonto', color: '#2563eb', isDefault: true, currentBalance: 0 }, balance: 3412.67, bankBalance: 3412.67, bankBalanceAt: '2026-11-26T07:42:00', pendingAmount: -77.82, upcomingAmount: -29.9, isBankLinked: true },
    { account: { id: 2, userId: 1, name: L.acc.savings, type: 'Tagesgeld', color: '#15803d', isDefault: false, currentBalance: 0 }, balance: 5008.3, bankBalance: 5008.3, bankBalanceAt: '2026-11-26T07:43:00', isBankLinked: true },
  ]
  const bankConnections = [
    { id: 1, bankName: lang === 'de' ? 'Musterbank' : 'Example Bank', blzCode: 12345678, finTsUrl: 'https://banking.example.org/fints', createdAt: '2026-01-05T09:00:00',
      accounts: [{ id: 1, accountId: 1, bankAccountNumber: '0532013000', iban: 'DE89370400440532013000', lastSync: '2026-11-26T07:42:00', syncStatus: 'Success', lastBankBalance: 3412.67, lastImportedCount: 6, isActive: true }] },
    { id: 2, bankName: lang === 'de' ? 'Musterbank' : 'Example Bank', blzCode: 12345678, finTsUrl: 'https://banking.example.org/fints', createdAt: '2026-01-05T09:05:00',
      accounts: [{ id: 2, accountId: 2, bankAccountNumber: '0532013001', iban: 'DE02120300000000202051', lastSync: '2026-11-26T07:43:00', syncStatus: 'Success', lastBankBalance: 5008.3, lastImportedCount: 1, isActive: true }] },
  ]
  const tx = L.tx.map(([description, amount, type, cat, accountId, date, pending], i) => {
    const categoryId = catKey[cat]
    return { id: 100 + i, userId: 1, amount, description, date, categoryId, accountId, debtId: null, type, notes: '', isBankSynced: true, isPending: !!pending, category: catOf(categoryId), account: accounts[accountId - 1].account,
      ...(i === 7 ? { recipientIban: 'DE89370400440532013000', recipientBic: 'COBADEFFXXX', mandateReference: 'M-2026-0815', creditorId: 'DE98ZZZ09999999999' } : {}),
      ...(i === 11 ? { categoryId: null, category: undefined, suggestedCategoryId: 1, suggestedCategoryName: L.cats.food, suggestedCategoryColor: '#16a34a' } : {}) }
  })
  const recurring = L.recurring.map(([description, amount, type, cat, accountId, dayOfMonth], i) => ({
    id: i + 1, description, amount, type, categoryId: catKey[cat], accountId, categoryName: catOf(catKey[cat]).name, categoryColor: catOf(catKey[cat]).color,
    accountName: accounts[accountId - 1].account.name, dayOfMonth, endDate: null, isActive: true, createdAt: '2026-01-01T00:00:00', monthlyOverrides: {} }))
  const suggestions = [{ pattern: 'bio', description: L.tx[6][0], amount: 41.8, type: 'Expense', categoryId: 1, categoryName: L.cats.food, categoryColor: '#16a34a', accountId: 1, occurrences: 4, suggestedDayOfMonth: 18, lastDate: '2026-11-18' }]
  const totalDash = {
    balance: 8420.97, income: 3608.3, expenses: 1299.36, incomeYtd: 37800, expensesYtd: 26914.3, recurringForecast: -245.5,
    categorySpending: [
      { id: 2, name: L.cats.home, color: '#6366f1', amount: 1034, children: [] }, { id: 1, name: L.cats.food, color: '#16a34a', amount: 119.62, children: [] },
      { id: 3, name: L.cats.mobility, color: '#d97706', amount: 72.15, children: [] },
      { id: 4, name: L.cats.leisure, color: '#ec4899', amount: 41.99, children: [{ id: 41, name: L.cats.streaming, color: '#ec4899', amount: 17.99 }, { id: 42, name: L.cats.cinema, color: '#be185d', amount: 24 }] },
      { id: 6, name: L.cats.health, color: '#dc2626', amount: 23.6, children: [] },
    ],
    trend: L.months.map((label, i) => ({ label, income: [3100, 3100, 3400, 3050, 3300, 3608][i], expenses: [2500, 2200, 3000, 2350, 2150, 1299][i] })),
    recentTransactions: tx.slice(0, 6).map((t) => ({ id: t.id, description: t.description, amount: t.amount, date: t.date, type: t.type, category: t.category && { name: t.category.name, color: t.category.color, icon: t.category.icon } })),
    budgetProgress: [],
  }
  const goals = L.goals.map(([name, targetAmount, currentAmount, deadline, icon, color, notes], i) => ({ id: 201 + i, name, targetAmount, currentAmount, deadline, color, icon, notes, accountId: i < 2 ? 1 : null, createdAt: '2026-01-01T00:00:00' }))
  const lenders = L.lender.map((name, i) => ({ id: i + 1, name, icon: 'account_balance', color: ['#be123c', '#0369a1'][i] }))
  const debts = L.debts.map(([name, originalAmount, remainingAmount, interestRate, monthlyPayment, startDate, color, lenderId], i) => ({
    id: 301 + i, name, originalAmount, remainingAmount, interestRate, introInterestRate: null, introMonths: null, monthlyPayment, startDate, notes: null, color, lenderId, accountId: i === 0 ? 1 : null,
    lender: lenderId ? lenders[lenderId - 1] : null, createdAt: startDate + 'T00:00:00' }))
  const budgets = [
    { id: 1, categoryId: 1, plannedAmount: 400, month: 11, year: 2026, actual: 119.62, category: catOf(1) },
    { id: 2, categoryId: 4, plannedAmount: 60, month: 11, year: 2026, actual: 41.99, category: catOf(4) },
    { id: 3, categoryId: 3, plannedAmount: 80, month: 11, year: 2026, actual: 72.15, category: catOf(3) },
    { id: 4, categoryId: 6, plannedAmount: 20, month: 11, year: 2026, actual: 23.6, category: catOf(6) },
  ]
  const users = L.users.map(([username, displayName, email, role], i) => ({ id: i + 1, username, displayName, email, role, createdAt: '2026-01-02T10:00:00Z', lastLoginAt: i === 2 ? null : '2026-11-26T08:00:00Z', mustChangePassword: i === 2, countdownEnabled: i === 1, countdownItemsJson: i === 1 ? JSON.stringify(L.countdown) : null }))
  const log = L.log.map(([username, action, category, occurredAt, targetName, detail, ipAddress], i) => ({ id: i + 1, userId: 1, username, action, category, occurredAt, ...(targetName ? { targetName } : {}), ...(detail ? { detail } : {}), ipAddress }))
  return { L, catList, accounts, bankConnections, tx, recurring, suggestions, totalDash, goals, lenders, debts, budgets, users, log }
}

/** Mocks the whole API for one page. opts: desktop (the Windows program), passkeyOnly, restart ('running-work' | 'step-up'), setupRequired, update (a state of the update display, see updateScenario), tan (sync asks for a confirmation). */
export async function mockApi(page, lang, opts = {}) {
  const d = build(lang)
  const SETTINGS = {
    featureGoals: true, featureDebts: true, featureBudgets: true, announcementEnabled: !!opts.announcement,
    announcementText: lang === 'de' ? 'Wartung am Freitag von 22:00 bis 23:00 Uhr.' : 'Maintenance on Friday from 10 pm to 11 pm.', announcementType: 'info',
    maintenanceEnabled: false, maintenanceMessage: lang === 'de' ? 'Klarix ist gleich wieder da.' : 'Klarix will be back in a moment.', securityMinPasswordLength: 8, securityRequireUppercase: false, securityRequireNumber: false,
    securityRequire2FA: false, updateCheckFrequency: 'start',
  }
  const scenario = updateScenario(lang, opts.update)
  const serverStats = { cpu: 34, memUsedBytes: 6.2e9, memTotalBytes: 16e9, hostname: 'klarix-server', os: 'Ubuntu 24.04', dotnetVersion: '11.0.0', cpuCores: 8,
    drives: [{ name: '/data', totalBytes: 5e11, usedBytes: 2.3e11, isAppDrive: true }, { name: '/backup', totalBytes: 1e12, usedBytes: 2.1e11, isAppDrive: false }] }
  const dbStats = { provider: 'sqlite', sqliteVersion: '3.53.4', file: '/data/klarix.db', dbSizeBytes: 3041280, walSizeBytes: 65536, journalMode: 'wal', synchronous: 'full', pageSizeBytes: 4096, freePages: 12, lastCheckpointAt: '2026-11-26T09:50:00Z',
    backups: { folder: '/data/backups', count: 23, last: { file: 'klarix-20261126-094512.db', kind: 'auto', createdAt: '2026-11-26T09:45:12Z', sizeBytes: 3041280 } } }
  const serverStatsDesktop = { ...serverStats, hostname: 'KLARIX-PC', os: 'Windows 11', drives: [{ name: 'C:', totalBytes: 5e11, usedBytes: 2.3e11, isAppDrive: true }] }
  const dbStatsDesktop = { ...dbStats, file: DESKTOP_DATA + '\\klarix.db', backups: { ...dbStats.backups, folder: DESKTOP_DATA + '\\backups' } }
  let syncPolls = 0

  await page.route(/\/api\//, (route) => {
    const req = route.request()
    const u = new URL(req.url())
    const p = u.pathname.replace(/^\/api/, '')
    const method = req.method()
    const json = (body, status = 200) => route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(body) })
    if (p === '/version') return json(opts.desktop ? VERSION_DESKTOP : VERSION)
    if (p === '/health') return json({ status: 'ok' })
    if (p === '/auth/rules') return json(RULES)
    if (p === '/auth/setup-required') return json(opts.setupRequired ? (opts.desktop ? { required: true, codeRequired: false } : { required: true, codeFile: 'setup-code.txt' }) : { required: false })
    // Windows program: an account whose only second factor is a passkey is refused (texts as in the backend, Messages.Auth)
    if (p === '/auth/login' && opts.passkeyOnly) return json({ code: 'auth.passkey_only_unavailable', errorId: 'AB12CD34EF', message: PASSKEY_ONLY[lang] }, 403)
    if (p === '/auth/step-up') return json({ stepUpToken: 'demo-step-up', expiresInSeconds: 300 })
    if (p === '/desktop') return json({ program: { dataFolder: DESKTOP_DATA, logFolder: DESKTOP_DATA + '\\logs', installationChannel: 'release', autostart: { enabled: false, blockedByWindows: false }, updates: { supported: true } } })
    if (p === '/desktop/open') return route.fulfill({ status: 204 })
    if (p === '/updates/desktop/restart' && opts.restart === 'step-up') return json({ code: 'auth.step_up_required', message: 'x', errorId: 'x' }, 403)
    if (p === '/updates/desktop/restart' && opts.restart === 'running-work') return json({ code: 'update.desktop.running_work', errorId: 'x', message: lang === 'de' ? 'Eine Bankabfrage läuft gerade. Beim Installieren wird sie abgebrochen.' : 'A bank sync is running. Installing cancels it.' }, 409)
    if (p === '/app-settings' || p === '/app-settings/public') return json(SETTINGS)
    if (p === '/accounts') return json(d.accounts)
    if (p === '/bank-connections') return json(d.bankConnections)
    if (/^\/bank-connections\/\d+\/sync\/start$/.test(p)) return json({ syncKey: 'demo' })
    if (/^\/bank-connections\/\d+\/sync\/demo$/.test(p)) {
      syncPolls += 1
      return json(opts.tan ? { status: 'TanRequired', tanMedium: lang === 'de' ? 'Beispielbank SecureApp' : 'Example Bank SecureApp' } : { status: 'Success', imported: 3 })
    }
    if (p === '/transactions') return json(d.tx)
    if (p === '/transactions/by-type') return json(d.tx.filter((t) => t.type === u.searchParams.get('type')))
    if (p === '/categories') return json(d.catList)
    if (p === '/budgets') return json(d.budgets)
    if (p === '/dashboard') return json(d.totalDash)
    if (p === '/dashboard/settings') return json({ months: 6, trendVariant: 'bar', catVariant: 'donut' })
    if (p === '/goals') return json(d.goals)
    if (p === '/debts') return json(d.debts)
    if (p === '/lenders') return json(d.lenders)
    if (p === '/payment-methods') return json(d.L.pm.map((name, i) => ({ id: i + 1, name, icon: ['credit_card', 'credit_card', 'payments'][i], color: ['#2563eb', '#7c3aed', '#0369a1'][i] })))
    if (p === '/anomalies') return json(d.L.anomalies)
    if (p === '/recurring-transactions') return json(d.recurring)
    if (p === '/recurring-transactions/suggestions') return json(d.suggestions)
    if (p === '/countdown') return json({ enabled: true, itemsJson: JSON.stringify(d.L.countdown) })
    if (p === '/whats-new' || p === '/whats-new/history') {
      const entries = [{ version: 'v2026.11.12', display: 'v2026.11.12', channel: 'release', platforms: '', content: { en: d.L.whatsNew, de: d.L.whatsNew } }]
      return json({ currentVersion: VERSION.version, display: VERSION.display, channel: 'release', autoOpen: false, entries })
    }
    if (p === '/updates' || p === '/updates/check') return json(scenario.status)
    // The run poll: 204 without a run, otherwise the run; the log of a run is plain text
    if (p === '/updates/run') return scenario.run ? json(scenario.run) : route.fulfill({ status: 204 })
    if (/^\/updates\/run\/[^/]+\/log$/.test(p)) return route.fulfill({ status: 200, contentType: 'text/plain; charset=utf-8', body: scenario.log })
    if (p === '/profile') return json({ username: 'mia', displayName: d.L.person, email: 'mia@example.org', playDashboardAnimations: true, iconPack: 'material' })
    if (p === '/profile/2fa/status') return json({ enabled: !!opts.twofa })
    if (p === '/profile/webauthn') return json(opts.passkeys ? [{ id: 1, name: 'Laptop', isDiscoverable: true, createdAt: '2026-11-23T09:15:00Z', lastUsedAt: '2026-11-25T08:00:00Z' }, { id: 2, name: lang === 'de' ? 'Sicherheitsschlüssel' : 'Security key', isDiscoverable: false, createdAt: '2026-11-10T09:15:00Z', lastUsedAt: null }] : [])
    if (p === '/system/server-stats') return json(opts.desktop ? serverStatsDesktop : serverStats)
    if (p === '/system/db-stats') return json(opts.desktop ? dbStatsDesktop : dbStats)
    if (p === '/system/connection') return json({ provider: 'sqlite', file: '/data/klarix.db', readOnly: true })
    if (p === '/thresholds' && method === 'GET') return json([{ metric: 'cpu', warn: 70, crit: 90 }, { metric: 'memory', warn: 80, crit: 95 }])
    if (p === '/users') return json(d.users)
    if (p === '/activity-log') return json({ items: d.log, total: d.log.length, page: 1, pageSize: 50 })
    if (p === '/activity-log/actions') return json([...new Set(d.log.map((l) => l.action))])
    if (p === '/about/licenses') return route.fulfill({ status: 200, contentType: 'text/markdown; charset=utf-8', body: '# Third-party licences\n\n## Frontend\n\n### Inter\n- Licence: SIL Open Font License 1.1\n\n### React\n- Licence: MIT\n\n### Example library\n- Licence: Apache-2.0\n' })
    return json({})
  })
}
