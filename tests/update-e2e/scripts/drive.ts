// Driver of the update end-to-end test: the API side of the scenario (setup with TOTP, invented data, fingerprints, update requests, run
// polling) and the Docker side (container facts), for the test stack of scripts/stack.sh. Plain Node (type stripping), no dependencies.
//
// The database of the stack is the SQLite file klarix.db in the data volume of the stack (E2E_DB=sqlite, the default). Only the old side of
// the "transition" scenario runs on PostgreSQL (E2E_DB=postgres, the stack of the last PostgreSQL release with its postgres service). Both
// are reached through helper containers or the Compose project, never through a database port.
//
//   node drive.ts setup                 first administrator with the setup code and an authenticator secret; invented data is not created here
//   node drive.ts seed                  invented accounts and bookings (SQL into the stack's database)
//   node drive.ts fingerprint [label]   row counts and checksums of the user data tables, printed as JSON (the SQLite side also lists the files
//                                       of the data folder: klarix.db, its sidecars, the marker file and any klarix.db.failed-* of a rollback,
//                                       and the database helper containers of the updater still around: after a run there must be none)
//   node drive.ts digest [label]        row counts and checksums of what the API returns (accounts, categories, goals, bookings): the same
//                                       view on PostgreSQL and on SQLite, so it can be compared across the move
//   node drive.ts status                GET /api/updates (short)
//   node drive.ts check                 POST /api/updates/check, prints status and offer
//   node drive.ts install <version>     POST /api/updates/install with step-up; prints the run id
//   node drive.ts wait                  polls GET /api/updates/run until the run is over (also through the restart), prints every state change
//   node drive.ts api <METHOD> <path> [json]   any call as the administrator (the step-up header is added for POST/PUT/DELETE)
//   node drive.ts request <target> [--age-min N] [--id UUID] [--from V]   writes a request.json into /update the way the app would (owner 1000, mode 600), for the refusal cases
//   node drive.ts facts                 version served, container image ids, updater heartbeat, binding file
//
// The credentials live in .run/creds.json (git-ignored, random per run, never printed).
import { execFileSync } from 'node:child_process'
import { existsSync, readFileSync, writeFileSync, mkdirSync } from 'node:fs'
import { createHash, createHmac, randomBytes } from 'node:crypto'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const here = dirname(fileURLToPath(import.meta.url))
const E2E = resolve(here, '..')
// The scratch folder of the harness (E2E_WORK like in scripts/lib.sh). The self-update of the updater needs a host path without spaces, so a run
// that tests it sets E2E_WORK to such a folder (the name must contain klarix-upd-e2e).
const RUN = process.env.E2E_WORK ? resolve(process.env.E2E_WORK) : join(E2E, '.run')
const PROJECT_DIR = join(RUN, 'project')
const CREDS = join(RUN, 'creds.json')
const BASE = `http://127.0.0.1:${process.env.E2E_APP_PORT ?? '5323'}`
const PROJECT = 'klarix-upd-e2e'

// ── helpers ───────────────────────────────────────────────────────────────────────────────────────────────────────────

const sh = (cmd: string, args: string[], input?: string): string =>
  execFileSync(cmd, args, { encoding: 'utf8', input, stdio: ['pipe', 'pipe', 'pipe'], env: { ...process.env, MSYS_NO_PATHCONV: '1' } }).toString()

const posix = (p: string) => p.replace(/\\/g, '/')
// Both files named explicitly, like scripts/lib.sh: the stack's .env also sets COMPOSE_FILE with ":", which Docker on Windows does not split.
const compose = (...args: string[]) =>
  sh('docker', ['compose', '--project-name', PROJECT, '--project-directory', posix(PROJECT_DIR), '-f', posix(join(PROJECT_DIR, 'compose.yaml')), '-f', posix(join(PROJECT_DIR, 'compose.e2e.yml')), ...args])
// PostgreSQL side (only the old stack of the transition scenario has a postgres service)
const DB = process.env.E2E_DB ?? 'sqlite'
const psql = (sql: string) => compose('exec', '-T', 'postgres', 'psql', '-U', 'klarix', '-d', 'klarix', '-tA', '-F', '|', '-c', sql).trim()
// SQLite side: a throwaway container with Node's built-in sqlite module opens the file in the data volume (same user as the app, no network).
// The script gets the database as "db", and "print(value)" writes one JSON line. A WAL database may be opened by a second process.
const SQLITE_IMAGE = process.env.E2E_SQLITE_IMAGE ?? 'node:26-alpine'
function sqliteRun(body: string, readOnly = false): any {
  const script = `const { DatabaseSync } = require('node:sqlite'); const crypto = require('node:crypto'); const fs = require('node:fs');
    const db = new DatabaseSync('/data/klarix.db'${readOnly ? ', { readOnly: true }' : ''}); db.exec('PRAGMA busy_timeout = 10000');
    const print = (v) => console.log(JSON.stringify(v)); const sha = (rows) => crypto.createHash('sha256').update(rows.map((r) => JSON.stringify(r)).join('\\n')).digest('hex');
    ${body}`
  const uid = process.env.E2E_PUID ?? '1000'
  const text = sh('docker', ['run', '--rm', '--network', 'none', '--user', `${uid}:${process.env.E2E_PGID ?? uid}`, '-v', `${PROJECT}_data:/data`, SQLITE_IMAGE, 'node', '--no-warnings', '-e', script]).trim()
  return JSON.parse(text.split('\n').pop() as string)
}
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms))

const ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
function base32(buf: Buffer): string {
  let bits = 0, value = 0, out = ''
  for (const byte of buf) { value = (value << 8) | byte; bits += 8; while (bits >= 5) { out += ALPHABET[(value >>> (bits - 5)) & 31]; bits -= 5 } }
  return out
}
function base32Decode(input: string): Buffer {
  let bits = 0, value = 0
  const bytes: number[] = []
  for (const c of input.replace(/[\s=-]/g, '').toUpperCase()) { value = (value << 5) | ALPHABET.indexOf(c); bits += 5; if (bits >= 8) { bytes.push((value >>> (bits - 8)) & 255); bits -= 8 } }
  return Buffer.from(bytes)
}
const totpAt = (secret: string, step: number): string => {
  const counter = Buffer.alloc(8); counter.writeBigUInt64BE(BigInt(step))
  const h = createHmac('sha1', base32Decode(secret)).update(counter).digest()
  const o = h[h.length - 1] & 15
  return String((((h[o] & 0x7f) << 24) | (h[o + 1] << 16) | (h[o + 2] << 8) | h[o + 3]) % 1_000_000).padStart(6, '0')
}

interface Creds { username: string; password: string; totp?: string; lastStep?: number }
const readCreds = (): Creds => JSON.parse(readFileSync(CREDS, 'utf8'))
const writeCreds = (c: Creds) => { mkdirSync(RUN, { recursive: true }); writeFileSync(CREDS, JSON.stringify(c), { mode: 0o600 }) }

/** The next authenticator code the server accepts: a step after the last used one (the server refuses a step it already took), within one step of now. */
async function nextCode(c: Creds): Promise<string> {
  for (;;) {
    const now = Math.floor(Date.now() / 30_000)
    const step = Math.max((c.lastStep ?? 0) + 1, now - 1)
    if (step <= now + 1) {
      c.lastStep = step
      writeCreds(c)
      return totpAt(c.totp!, step)
    }
    await sleep(1000)
  }
}

interface Reply { status: number; body: any; headers: Headers }
async function http(method: string, path: string, body?: unknown, headers: Record<string, string> = {}): Promise<Reply> {
  const res = await fetch(BASE + path, {
    method,
    headers: { 'X-Klarix-Request': '1', ...(body !== undefined ? { 'content-type': 'application/json' } : {}), ...headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  const text = await res.text()
  let parsed: any = text
  try { parsed = text ? JSON.parse(text) : null } catch { /* not JSON */ }
  return { status: res.status, body: parsed, headers: res.headers }
}

async function login(): Promise<{ token: string; creds: Creds }> {
  const creds = readCreds()
  const first = await http('POST', '/api/auth/login', { username: creds.username, password: creds.password })
  if (first.status !== 200) throw new Error(`login: ${first.status} ${JSON.stringify(first.body)}`)
  if (first.body.twoFactorRequired) {
    const second = await http('POST', '/api/auth/login/verify-2fa', { twoFactorToken: first.body.twoFactorToken, code: await nextCode(creds) })
    if (second.status !== 200) throw new Error(`2fa: ${second.status} ${JSON.stringify(second.body)}`)
    return { token: second.body.token, creds }
  }
  return { token: first.body.token, creds }
}

async function authed(method: string, path: string, body?: unknown, stepUp = false): Promise<Reply> {
  const { token, creds } = await login()
  const headers: Record<string, string> = { authorization: `Bearer ${token}` }
  if (stepUp) {
    const payload: Record<string, string> = { password: creds.password }
    if (creds.totp) payload.code = await nextCode(creds)
    const su = await http('POST', '/api/auth/step-up', payload, headers)
    if (su.status !== 200) throw new Error(`step-up: ${su.status} ${JSON.stringify(su.body)}`)
    headers['X-Klarix-StepUp'] = su.body.stepUpToken
  }
  return http(method, path, body, headers)
}

const out = (v: unknown) => console.log(typeof v === 'string' ? v : JSON.stringify(v, null, 2))

// ── commands ──────────────────────────────────────────────────────────────────────────────────────────────────────────

async function setup() {
  const logs = compose('logs', 'klarix')
  const code = /Setup-Code ([A-Z0-9-]{20,})/.exec(logs)?.[1]
  if (!code) throw new Error('no setup code in the app log (already set up?)')
  const creds: Creds = { username: 'upd-admin', password: 'A' + randomBytes(12).toString('hex') + '7' }
  const made = await http('POST', '/api/auth/setup', { username: creds.username, password: creds.password, displayName: 'Update Test', setupCode: code })
  if (made.status >= 300) throw new Error(`setup: ${made.status} ${JSON.stringify(made.body)}`)
  writeCreds(creds)
  const { token } = await login()
  const headers = { authorization: `Bearer ${token}` }
  const s = await http('POST', '/api/profile/2fa/setup', undefined, headers)
  if (s.status !== 200) throw new Error(`2fa setup: ${s.status} ${JSON.stringify(s.body)}`)
  creds.totp = s.body.manualEntryKey
  creds.lastStep = Math.floor(Date.now() / 30_000) - 1
  writeCreds(creds)
  const confirmed = await http('POST', '/api/profile/2fa/confirm', { code: await nextCode(creds) }, headers)
  if (confirmed.status !== 200) throw new Error(`2fa confirm: ${confirmed.status} ${JSON.stringify(confirmed.body)}`)
  out({ setup: 'done', user: creds.username, totp: 'enabled' })
}

async function seed() {
  // Invented: three accounts, 60 bookings with made-up descriptions and amounts. No name or figure comes from a real database.
  const user = readCreds().username
  const amounts = Array.from({ length: 60 }, (_, i) => ({ n: i + 1, amount: (((i * 37) % 250) + 5 + (i % 7) / 10).toFixed(2), type: i % 4 === 0 ? 0 : 1 }))
  if (DB === 'postgres') {
    const rows: string[] = []
    const insertAccounts = `
      insert into "Accounts" ("UserId","Name","Type","Color","IsDefault","CurrentBalance")
      select u."Id", a.name, 0, '#3457d5', a.def, a.bal
      from "Users" u, (values ('Testkonto Alpha', true, 1200.00), ('Testkonto Beta', false, 300.50), ('Testkonto Gamma', false, 75.25)) as a(name, def, bal)
      where u."Username" = '${user}' returning "Id";`
    const ids = psql(insertAccounts).split('\n').filter((l) => /^\d+$/.test(l.trim())).map((l) => l.trim())
    if (ids.length !== 3) throw new Error(`accounts not created: ${ids}`)
    for (const a of amounts) rows.push(`('${ids[(a.n - 1) % 3]}','Testbuchung ${String(a.n).padStart(2, '0')}',${a.amount},${a.type},now() - interval '${a.n - 1} days')`)
    psql(`insert into "Transactions" ("UserId","AccountId","Description","Amount","Type","Date","Notes","IsBankSynced","IsPending")
      select a."UserId", v.acc::int, v.d, v.amt, v.t, v.dt, '', false, false from (values ${rows.join(',')}) as v(acc,d,amt,t,dt)
      join "Accounts" a on a."Id" = v.acc::int;`)
    out({ db: 'postgres', accounts: ids.length, bookings: rows.length })
    return
  }
  const result = sqliteRun(`
    const user = db.prepare('select "Id" from "Users" where "Username" = ?').get(${JSON.stringify(user)});
    if (!user) throw new Error('no such user');
    const addAccount = db.prepare('insert into "Accounts" ("UserId","Name","Type","Color","IsDefault","CurrentBalance") values (?,?,0,\\'#3457d5\\',?,?) returning "Id"');
    const ids = [['Testkonto Alpha', 1, '1200.00'], ['Testkonto Beta', 0, '300.50'], ['Testkonto Gamma', 0, '75.25']].map((a) => addAccount.get(user.Id, a[0], a[1], a[2]).Id);
    const addBooking = db.prepare('insert into "Transactions" ("UserId","AccountId","Description","Amount","Type","Date","Notes","IsBankSynced","IsPending") values (?,?,?,?,?,?,\\'\\',0,0)');
    db.exec('begin');
    for (const a of ${JSON.stringify(amounts)}) {
      const day = new Date(Date.now() - (a.n - 1) * 86400000).toISOString().replace('T', ' ').replace('Z', '').padEnd(27, '0');
      addBooking.run(user.Id, ids[(a.n - 1) % 3], 'Testbuchung ' + String(a.n).padStart(2, '0'), a.amount, a.type, day);
    }
    db.exec('commit');
    print({ db: 'sqlite', accounts: ids.length, bookings: ${amounts.length} });`)
  out(result)
}

function fingerprint(label = '') {
  if (DB === 'postgres') {
    const table = (name: string, order = '"Id"') => {
      const r = psql(`select count(*), coalesce(md5(string_agg(t::text, '|' order by ${order})), '-') from "${name}" t`).split('|')
      return { rows: Number(r[0]), md5: r[1] }
    }
    out({
      label,
      db: 'postgres',
      at: new Date().toISOString(),
      Users: { rows: Number(psql('select count(*) from "Users"')) },
      Accounts: table('Accounts'),
      Transactions: table('Transactions'),
      marker: psql(`select to_regclass('public.update_e2e_marker') is not null`) === 't',
      migrations: Number(psql('select count(*) from "__EFMigrationsHistory"')),
      markerMigration: psql(`select count(*) from "__EFMigrationsHistory" where "MigrationId" like '%UpdateE2eMarker'`),
      databases: psql(`select string_agg(datname, ',' order by datname) from pg_database where datname like 'klarix%'`),
    })
    return
  }
  const result = sqliteRun(`
    const table = (name) => { const rows = db.prepare('select * from "' + name + '" order by "Id"').all(); return { rows: rows.length, sha256: rows.length ? sha(rows) : '-' }; };
    const hasTable = (name) => !!db.prepare("select 1 from sqlite_schema where type = 'table' and name = ?").get(name);
    print({
      Users: { rows: db.prepare('select count(*) as n from "Users"').get().n },
      Accounts: table('Accounts'),
      Transactions: table('Transactions'),
      marker: hasTable('update_e2e_marker'),
      migrations: db.prepare('select count(*) as n from "__EFMigrationsHistory"').get().n,
      markerMigration: db.prepare('select count(*) as n from "__EFMigrationsHistory" where "MigrationId" like ?').get('%UpdateE2eMarker').n,
      integrity: db.prepare('pragma integrity_check').get().integrity_check,
      files: fs.readdirSync('/data').filter((n) => n.startsWith('klarix')).sort(),
    });`)
  // The updater starts a short-lived helper container per database action and removes it again (label com.klarix.updater.helper=db).
  const helpers = sh('docker', ['ps', '-a', '--filter', 'label=com.klarix.updater.helper=db', '--format', '{{.Names}}']).trim().split('\n').filter(Boolean)
  out({ label, db: 'sqlite', at: new Date().toISOString(), ...result, helpers })
}

/** What the API returns, summarised: the same on PostgreSQL and on SQLite, so a move from one to the other can be compared. */
async function digest(label = '') {
  const sha = (v: unknown) => createHash('sha256').update(JSON.stringify(v)).digest('hex')
  const result: Record<string, unknown> = { label, at: new Date().toISOString() }
  for (const what of ['accounts', 'categories', 'goals', 'transactions']) {
    const r = await authed('GET', `/api/${what}`)
    if (r.status !== 200) throw new Error(`${what}: ${r.status}`)
    const list = (r.body as any[]).slice().sort((a, b) => a.id - b.id)
    result[what] = { rows: list.length, sha256: sha(list) }
  }
  out(result)
}

async function status() {
  const r = await authed('GET', '/api/updates')
  const b = r.body
  out({ http: r.status, status: b.status, current: b.currentVersion, platform: b.platform, mode: b.install?.mode, updater: b.install?.updater, run: b.install?.run && { id: b.install.run.runId, state: b.install.run.state }, latest: b.latest?.version, checkedAt: b.checkedAt, error: b.error })
}

async function check() {
  const r = await authed('POST', '/api/updates/check')
  out({ http: r.status, status: r.body.status, current: r.body.currentVersion, latest: r.body.latest?.version, mode: r.body.install?.mode })
}

async function install(version: string) {
  const r = await authed('POST', '/api/updates/install', { targetVersion: version }, true)
  out({ http: r.status, body: r.body })
}

async function wait() {
  let last = ''
  const deadline = Date.now() + 15 * 60_000
  while (Date.now() < deadline) {
    try {
      const r = await authed('GET', '/api/updates/run')
      const b = r.body
      const line = r.status === 204 ? 'no run' : `${b.state} step=${b.step ?? '-'} ${b.progress ?? 0}% appOffline=${b.appOffline} migrationsRan=${b.migrationsRan} dbRestored=${b.databaseRestored} backup=${b.backupFile ?? '-'}${b.error ? ` error=${b.error.code}` : ''}`
      if (line !== last) { console.log(`${new Date().toISOString().slice(11, 19)} ${line}`); last = line }
      if (r.status === 200 && ['succeeded', 'refused', 'failed', 'rolled_back', 'rollback_failed', 'interrupted'].includes(b.state)) { out(b); return }
    } catch (e) {
      const line = `app unreachable (${(e as Error).message.slice(0, 60)})`
      if (line !== last) { console.log(`${new Date().toISOString().slice(11, 19)} ${line}`); last = line }
    }
    await sleep(2000)
  }
  throw new Error('run did not finish in 15 minutes')
}

async function facts() {
  const version = await http('GET', '/api/version')
  const ids = sh('docker', ['ps', '-a', '--filter', `label=com.docker.compose.project=${PROJECT}`, '--format', '{{.Names}}|{{.Image}}|{{.ID}}|{{.Status}}']).trim().split('\n')
  const inspect = sh('docker', ['inspect', '-f', '{{.Name}} {{.Image}} {{index .Config.Labels "org.opencontainers.image.version"}} {{index .Config.Labels "com.docker.compose.project.working_dir"}}',
    ...ids.map((l) => l.split('|')[2])]).trim()
  let heartbeat = ''
  let binding = ''
  // The updater image has no cat: a throwaway alpine reads the volumes read-only (the files are private to the updater's user, root may read them).
  const volume = (name: string, file: string) => {
    try { return sh('docker', ['run', '--rm', '-v', `${PROJECT}_${name}:/v:ro`, 'alpine:3.24', 'cat', `/v/${file}`]).trim() } catch (e) { return `unreadable: ${(e as Error).message.split(String.fromCharCode(10))[0].slice(0, 120)}` }
  }
  heartbeat = volume('update', 'updater.json')
  binding = volume('updater_state', 'project-binding.json')
  out({ served: version.body, containers: ids, inspect: inspect.split('\n'), heartbeat: tryJson(heartbeat), binding: tryJson(binding) })
}
async function request(argv: string[]) {
  const target = argv[0]
  const opt = (name: string) => { const i = argv.indexOf(name); return i >= 0 ? argv[i + 1] : undefined }
  const from = opt('--from') ?? (await authed('GET', '/api/updates')).body.currentVersion
  const id = opt('--id') ?? crypto.randomUUID()
  const at = new Date(Date.now() - Number(opt('--age-min') ?? 0) * 60_000).toISOString().replace(/.d{3}Z$/, 'Z')
  const body = { schema: 1, id, action: 'update', fromVersion: from, targetVersion: target, targetChannel: 'nightly', requestedAt: at, requestedBy: { userId: 1, userName: 'upd-admin' } }
  // a throwaway alpine writes it as root and hands it over to the app's user, then renames it into place (the app's own write is atomic as well)
  sh('docker', ['run', '--rm', '-i', '-v', `${PROJECT}_update:/u`, 'alpine:3.24', 'sh', '-c', 'cat > /u/.req.tmp && chown 1000:1000 /u/.req.tmp && chmod 600 /u/.req.tmp && mv /u/.req.tmp /u/request.json'], JSON.stringify(body))
  out({ written: body })
}

// status.json of the updater straight from the shared volume (no sign-in: the login of the API is rate limited, a poll loop must not use it)
function runfile() {
  const raw = sh('docker', ['run', '--rm', '-v', `${PROJECT}_update:/v:ro`, 'alpine:3.24', 'sh', '-c', 'cat /v/status.json 2>/dev/null || echo {}']).trim()
  return tryJson(raw) as any
}
const tryJson = (s: string) => { try { return JSON.parse(s) } catch { return s } }

const [cmd, ...args] = process.argv.slice(2)
try {
  if (cmd === 'setup') await setup()
  else if (cmd === 'seed') await seed()
  else if (cmd === 'fingerprint') fingerprint(args[0])
  else if (cmd === 'digest') await digest(args[0])
  else if (cmd === 'status') await status()
  else if (cmd === 'check') await check()
  else if (cmd === 'install') await install(args[0])
  else if (cmd === 'wait') await wait()
  else if (cmd === 'facts') await facts()
  else if (cmd === 'request') await request(args)
  else if (cmd === 'runfile') out(runfile())
  else if (cmd === 'untilend') { const id = args[0]; for (let i = 0; i < 150; i += 1) { const r = runfile(); if (r.runId === id && ['succeeded', 'refused', 'failed', 'rolled_back', 'rollback_failed', 'interrupted'].includes(r.state)) { out({ runId: r.runId, state: r.state, step: r.step, error: r.error }); break } await sleep(2000) } }
  else if (cmd === 'totp') { const c = readCreds(); out(await nextCode(c)) }
  else if (cmd === 'api') { const r = await authed(args[0], args[1], args[2] ? JSON.parse(args[2]) : undefined, args[0] !== 'GET'); out({ http: r.status, body: r.body }) }
  else { console.error('usage: node drive.ts setup|seed|fingerprint|digest|status|check|install <version>|wait|facts|api <METHOD> <path> [json]'); process.exitCode = 2 }
} catch (e) {
  console.error(`[drive] ${(e as Error).message}`)
  process.exitCode = 1
}
void existsSync
