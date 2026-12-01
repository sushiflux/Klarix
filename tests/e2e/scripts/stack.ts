// Builds, starts and stops the e2e stack:
//   - the REAL Release backend (dotnet publish -c Release) with a fresh data folder and a fresh database,
//   - a throwaway PostgreSQL (container, own free loopback port) or an external server (CI service) with a new database per run,
//   - the built frontend (served by the backend itself, as in production),
//   - a small reverse proxy in front (scripts/proxy.ts) and the Playwright server (official Docker image).
// Every port is bound to 127.0.0.1. Usage: node scripts/stack.ts build|up|down
import { spawn, spawnSync } from 'node:child_process'
import { copyFileSync, existsSync, mkdirSync, openSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { createServer } from 'node:net'
import { randomBytes } from 'node:crypto'
import { join } from 'node:path'
import pg from 'pg'
import { stopLeftovers as stopVisibleLeftovers } from './visible/visible.ts'
import { E2E_DIR, FEED_PATH, PG_CONTAINER, PG_IMAGE, PORTS, PW_CONTAINER, REPO_ROOT, RUN_DIR, STATE_FILE, UPDATE_DIR, type StackState } from './config.ts'

const isWindows = process.platform === 'win32'
const PUBLISH_DIR = join(RUN_DIR, 'publish')
const WEB_DIR = join(RUN_DIR, 'web')
const DATA_DIR = join(RUN_DIR, 'data')
export const BACKEND_LOG = join(RUN_DIR, 'backend.log')

function log(message: string) {
  console.log(`[e2e] ${message}`)
}

function run(cmd: string, args: string[], options: { cwd?: string; env?: NodeJS.ProcessEnv; quiet?: boolean } = {}) {
  const result = spawnSync(cmd, args, {
    cwd: options.cwd,
    env: { ...process.env, ...options.env },
    encoding: 'utf8',
    stdio: options.quiet ? 'pipe' : ['ignore', 'inherit', 'inherit'],
  })
  return result
}

function mustRun(cmd: string, args: string[], options: { cwd?: string; env?: NodeJS.ProcessEnv } = {}) {
  const result = run(cmd, args, options)
  if (result.status !== 0) throw new Error(`${cmd} ${args.join(' ')} failed with exit code ${result.status}`)
}

/** On Windows a path for a Docker bind mount must use forward slashes and keep the drive letter. */
function dockerPath(path: string): string {
  return path.replace(/\\/g, '/')
}

export async function freePort(): Promise<number> {
  return await new Promise((resolve, reject) => {
    const server = createServer()
    server.once('error', reject)
    server.listen(0, '127.0.0.1', () => {
      const address = server.address()
      const port = typeof address === 'object' && address ? address.port : 0
      server.close(() => resolve(port))
    })
  })
}

async function waitFor(what: string, check: () => Promise<boolean>, timeoutMs = 90_000) {
  const deadline = Date.now() + timeoutMs
  let lastError: unknown
  while (Date.now() < deadline) {
    try {
      if (await check()) return
    } catch (error) {
      lastError = error
    }
    await new Promise((r) => setTimeout(r, 300))
  }
  throw new Error(`Timeout waiting for ${what}${lastError ? `: ${String(lastError)}` : ''}`)
}

// ── build ───────────────────────────────────────────────────────────────────────────────────────────────────────────

/** Builds the frontend (release channel) and publishes the backend (Release), both below tests/e2e/.run. */
export function build() {
  mkdirSync(RUN_DIR, { recursive: true })

  log('building the frontend (vite build --mode e2e, channel release)')
  const vite = join(REPO_ROOT, 'frontend', 'node_modules', 'vite', 'bin', 'vite.js')
  if (!existsSync(vite)) throw new Error('frontend/node_modules is missing: run "npm ci" in frontend/ first.')
  rmSync(WEB_DIR, { recursive: true, force: true })
  // The direct vite call skips the npm "prebuild" hook, so the generated HTML manual (frontend/public/handbuch) is built here first.
  // Same command as "npm run docs:web" in frontend/, without the npm.cmd shim (spawn without a shell fails on Windows).
  mustRun(process.execPath, [join(REPO_ROOT, 'scripts', 'docs', 'build-web.mjs')], { cwd: join(REPO_ROOT, 'frontend') })
  // --mode e2e: the only build mode that contains the update demo switch (?updateDemo=...) the update specs drive; shipped builds never do
  mustRun(process.execPath, [vite, 'build', '--mode', 'e2e', '--outDir', WEB_DIR, '--emptyOutDir'], { cwd: join(REPO_ROOT, 'frontend'), env: { KLARIX_CHANNEL: 'release' } })

  log('publishing the backend (Release)')
  rmSync(PUBLISH_DIR, { recursive: true, force: true })
  // --artifacts-path keeps bin/obj of this build away from the ones of the developer's own builds
  mustRun('dotnet', [
    'publish', join(REPO_ROOT, 'backend', 'Klarix.Api.csproj'), '-c', 'Release',
    '--artifacts-path', join(RUN_DIR, 'artifacts'), '-o', PUBLISH_DIR,
  ])

  // Deterministic version and changelog next to the binaries (the backend reads them from there): "What's new" tests must not depend on
  // the real release history.
  copyFileSync(join(E2E_DIR, 'fixtures', 'version.txt'), join(PUBLISH_DIR, 'version.txt'))
  copyFileSync(join(E2E_DIR, 'fixtures', 'CHANGELOG.md'), join(PUBLISH_DIR, 'CHANGELOG.md'))
}

// ── processes ───────────────────────────────────────────────────────────────────────────────────────────────────────

function killTree(pid: number | undefined) {
  if (!pid) return
  try {
    if (isWindows) spawnSync('taskkill', ['/PID', String(pid), '/T', '/F'], { stdio: 'ignore' })
    else process.kill(pid, 'SIGTERM')
  } catch {
    /* already gone */
  }
}

function dockerRemove(name: string) {
  run('docker', ['rm', '-f', name], { quiet: true })
}

function readStateIfAny(): StackState | null {
  try {
    return JSON.parse(readFileSync(STATE_FILE, 'utf8')) as StackState
  } catch {
    return null
  }
}

/**
 * The headless browser: the official Playwright image as a Playwright server on 127.0.0.1:5328 (and, on Docker Desktop, the localhost relay).
 * The visible mode starts it late, only for the specs that must run headless (scripts/run.ts).
 */
export async function startBrowserContainer() {
  // The Playwright server from the official image; the npm package of this folder is mounted, so client and server versions match
  const version = (JSON.parse(readFileSync(join(E2E_DIR, 'node_modules', '@playwright', 'test', 'package.json'), 'utf8')) as { version: string }).version
  const image = `mcr.microsoft.com/playwright:v${version}-noble`
  log(`starting the Playwright server (${image}) on 127.0.0.1:${PORTS.playwright}`)
  const dockerArgs = ['run', '-d', '--rm', '--name', PW_CONTAINER, '--init', '--ipc=host', '-v', `${dockerPath(E2E_DIR)}:/work:ro`, '-w', '/work']
  if (process.platform === 'linux') dockerArgs.push('--network', 'host')
  else dockerArgs.push('-p', `127.0.0.1:${PORTS.playwright}:${PORTS.playwright}`)
  dockerArgs.push(image, 'npx', 'playwright', 'run-server', '--port', String(PORTS.playwright), '--host', process.platform === 'linux' ? '127.0.0.1' : '0.0.0.0', '--path', '/klarix')
  mustRun('docker', dockerArgs, { env: { MSYS_NO_PATHCONV: '1' } })
  await waitFor('the Playwright server', async () => {
    const logs = run('docker', ['logs', PW_CONTAINER], { quiet: true })
    return `${logs.stdout}${logs.stderr}`.includes('Listening on')
  }, 120_000)

  // Docker Desktop: the browser reaches the app as host.docker.internal (plain http, not a secure context). A small relay inside the container
  // also offers it as localhost, which is one: specs that need WebAuthn use that address (BROWSER_SECURE_URL). On Linux (host network) no relay is
  // needed, localhost already is the host. An IP address (127.0.0.1) would not do for WebAuthn: the browser refuses it as a relying party ID.
  if (process.platform !== 'linux') {
    const port = String(PORTS.frontend)
    mustRun('docker', ['exec', '-d', PW_CONTAINER, 'node', '/work/scripts/relay.ts', port, 'host.docker.internal', port], { env: { MSYS_NO_PATHCONV: '1' } })
    await waitFor('the localhost relay in the Playwright container', async () => {
      const script = `fetch('http://localhost:${port}/api/health').then((r) => process.exit(r.ok ? 0 : 1), () => process.exit(1))`
      return run('docker', ['exec', PW_CONTAINER, 'node', '-e', script], { quiet: true }).status === 0
    }, 30_000)
  }
}

// ── up ──────────────────────────────────────────────────────────────────────────────────────────────────────────────

/**
 * Starts the stack. `browser: 'none'` skips the Playwright container: the visible browser mode (scripts/visible/visible.ts) serves the browser from the host.
 */
export async function up(options: { browser?: 'container' | 'none' } = {}): Promise<StackState> {
  // Leftovers of an aborted run (processes, containers, database) go first
  await down({ quiet: true })
  mkdirSync(RUN_DIR, { recursive: true })
  if (!existsSync(join(PUBLISH_DIR, 'Klarix.Api.dll')) || !existsSync(join(WEB_DIR, 'index.html'))) {
    throw new Error('Nothing built yet. Run "npm run stack:build" (npm test does it for you).')
  }

  // PostgreSQL: the CI service container (E2E_PG_HOST) or a throwaway container on a free loopback port
  const database = `klarix_e2e_${Date.now().toString(36)}`
  let pgState: StackState['pg']
  if (process.env.E2E_PG_HOST) {
    pgState = {
      host: process.env.E2E_PG_HOST, port: Number(process.env.E2E_PG_PORT || 5432),
      user: process.env.E2E_PG_USER || 'postgres', password: process.env.E2E_PG_PASSWORD || '', database, external: true,
    }
  } else {
    const port = await freePort()
    const password = randomBytes(12).toString('hex')
    log(`starting ${PG_IMAGE} on 127.0.0.1:${port}`)
    mustRun('docker', [
      'run', '-d', '--rm', '--name', PG_CONTAINER, '-e', `POSTGRES_PASSWORD=${password}`, '-p', `127.0.0.1:${port}:5432`, PG_IMAGE,
    ])
    pgState = { host: '127.0.0.1', port, user: 'postgres', password, database, external: false }
  }
  await waitFor('PostgreSQL', async () => {
    const client = new pg.Client({ host: pgState.host, port: pgState.port, user: pgState.user, password: pgState.password, database: 'postgres' })
    try {
      await client.connect()
      await client.query('select 1')
      return true
    } finally {
      await client.end().catch(() => {})
    }
  })

  rmSync(DATA_DIR, { recursive: true, force: true })
  mkdirSync(DATA_DIR, { recursive: true })
  // The folder the app shares with the updater (empty = no updater) and the release feed the update check reads: both start empty
  rmSync(UPDATE_DIR, { recursive: true, force: true })
  mkdirSync(UPDATE_DIR, { recursive: true })
  rmSync(FEED_PATH, { force: true })
  rmSync(join(PUBLISH_DIR, 'appsettings.Production.json'), { force: true })

  // Kept in the run state (tests/e2e/.run, not committed) so a spec can mint an access token that is already expired (support/jwt.ts)
  const jwtSecret = randomBytes(48).toString('base64')
  const adminPassword = `A${randomBytes(12).toString('hex')}7`
  const userPassword = `U${randomBytes(12).toString('hex')}7`

  // The backend: real Release publish output, production environment, secrets generated per run
  log(`starting the backend on 127.0.0.1:${PORTS.backend}`)
  const out = openSync(BACKEND_LOG, 'w')
  const backend = spawn('dotnet', [join(PUBLISH_DIR, 'Klarix.Api.dll')], {
    cwd: PUBLISH_DIR,
    detached: true,
    windowsHide: true,
    stdio: ['ignore', out, out],
    env: {
      ...process.env,
      ASPNETCORE_ENVIRONMENT: 'Production',
      ASPNETCORE_URLS: `http://127.0.0.1:${PORTS.backend}`,
      DATA_PATH: DATA_DIR,
      Frontend__Path: WEB_DIR,
      KLARIX_CHANNEL: 'release',
      DB_HOST: pgState.host, DB_PORT: String(pgState.port), DB_NAME: pgState.database, DB_USER: pgState.user, DB_PASSWORD: pgState.password,
      Jwt__Secret: jwtSecret,
      Encryption__Key: randomBytes(48).toString('base64'),
      // The browser inside the container reaches the app under this host name (a name other than localhost needs the allowlist)
      ALLOWED_HOSTS: 'host.docker.internal',
      // The suite points bank connections at 127.0.0.1 (a port nobody listens on, so the first fetch fails with 'connection refused'). The SSRF
      // protection refuses loopback by default (bank.url_not_allowed); this is the documented operator switch for a bank test server in the own
      // network. Unspecified, multicast, reserved and cloud-metadata addresses stay refused even then, which specs/security.spec.ts uses to cover the
      // refusal message against the real server. The assertions of the bank specs are unchanged (bank.unreachable).
      FINTS_ALLOW_PRIVATE_HOSTS: 'true',
      // The update check never reaches GitHub: it asks the release feed of the proxy below (an empty list until a spec publishes an offer), a
      // loopback address, which the app accepts without any switch. KLARIX_UPDATE_DIR is the folder shared with the updater; without a heartbeat in it
      // there is no updater.
      UPDATE_API_BASE: `http://127.0.0.1:${PORTS.frontend}/__e2e/feed`,
      KLARIX_UPDATE_DIR: UPDATE_DIR,
      DOTNET_NOLOGO: 'true',
      DOTNET_CLI_TELEMETRY_OPTOUT: 'true',
    },
  })
  backend.unref()
  const state: StackState = { dataDir: DATA_DIR, jwtSecret, adminPassword, userPassword, pg: pgState, pids: { backend: backend.pid }, startedAt: new Date().toISOString() }
  writeFileSync(STATE_FILE, JSON.stringify(state, null, 2))
  await waitFor('the backend', async () => (await fetch(`http://127.0.0.1:${PORTS.backend}/api/health`)).ok, 120_000)

  // The reverse proxy (see proxy.ts)
  const proxy = spawn(process.execPath, [join(E2E_DIR, 'scripts', 'proxy.ts')], {
    cwd: E2E_DIR,
    detached: true,
    windowsHide: true,
    stdio: ['ignore', out, out],
    env: { ...process.env, E2E_PROXY_PORT: String(PORTS.frontend), E2E_TARGET_PORT: String(PORTS.backend) },
  })
  proxy.unref()
  state.pids.proxy = proxy.pid
  writeFileSync(STATE_FILE, JSON.stringify(state, null, 2))
  await waitFor('the proxy', async () => (await fetch(`http://127.0.0.1:${PORTS.frontend}/api/health`)).ok)

  if ((options.browser ?? 'container') === 'container') await startBrowserContainer()

  // The first start writes the setup code; wait for it so the first test can read it without a race
  await waitFor('the setup code file', async () => existsSync(join(DATA_DIR, 'setup-code.txt')), 30_000)
  log('stack is up')
  return state
}

// ── down ────────────────────────────────────────────────────────────────────────────────────────────────────────────

export async function down(options: { quiet?: boolean } = {}) {
  const state = readStateIfAny()
  killTree(state?.pids.backend)
  killTree(state?.pids.proxy)
  stopVisibleLeftovers()
  dockerRemove(PW_CONTAINER)
  dockerRemove(PG_CONTAINER)
  if (state?.pg.external) {
    // A CI service container lives on: drop the database of this run
    const client = new pg.Client({ host: state.pg.host, port: state.pg.port, user: state.pg.user, password: state.pg.password, database: 'postgres' })
    try {
      await client.connect()
      await client.query(`drop database if exists "${state.pg.database}" with (force)`)
    } catch {
      /* the server may already be gone */
    } finally {
      await client.end().catch(() => {})
    }
  }
  // Give the OS a moment to release the ports: wait until nothing answers any more
  if (state) {
    await waitFor('the backend to stop', async () => {
      try {
        await fetch(`http://127.0.0.1:${PORTS.backend}/api/health`)
        return false
      } catch {
        return true
      }
    }, 30_000).catch(() => {})
    rmSync(STATE_FILE, { force: true })
  }
  if (!options.quiet) log('stack is down')
}

// ── CLI ─────────────────────────────────────────────────────────────────────────────────────────────────────────────

if (process.argv[1] && process.argv[1].replace(/\\/g, '/').endsWith('scripts/stack.ts')) {
  const command = process.argv[2]
  try {
    if (command === 'build') build()
    else if (command === 'up') {
      try {
        // --no-browser: the visible mode starts its own browser server (scripts/run.ts)
        await up({ browser: process.argv.includes('--no-browser') ? 'none' : 'container' })
      } catch (error) {
        await down({ quiet: true })
        throw error
      }
    }
    else if (command === 'down') await down()
    else {
      console.error('Usage: node scripts/stack.ts build|up|down')
      process.exitCode = 2
    }
  } catch (error) {
    console.error(`[e2e] ${error instanceof Error ? error.message : String(error)}`)
    process.exitCode = 1
  }
}
