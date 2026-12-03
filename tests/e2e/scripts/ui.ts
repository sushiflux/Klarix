// "npm run test:ui": the same stack as "npm test", but Playwright runs in UI mode, served as a web page on 127.0.0.1 (never on another interface).
// The script prints the address; open it in a browser to start tests and follow every step (action list, DOM snapshots, screenshots, console,
// network). The browser that runs the tests stays the headless Chromium of the stack; UI mode shows what it does, it is not a window of its own.
// Phase: "main" by default, "npm run test:ui:instance" (or E2E_PHASE=instance) for the instance phase. E2E_SKIP_BUILD=1 reuses the last build.
// Arguments after "--" go to Playwright (for example a project filter). Ctrl+C or closing UI mode tears the stack down again.
import { spawn, spawnSync } from 'node:child_process'
import { join } from 'node:path'
import { E2E_DIR } from './config.ts'
import { build, down, freePort, up } from './stack.ts'

const args = process.argv.slice(2)
const phase = args.includes('--instance') || process.env.E2E_PHASE === 'instance' ? 'instance' : 'main'
const passThrough = args.filter((arg) => arg !== '--instance')
let exitCode = 1

async function main() {
  await down({ quiet: true })
  if (process.env.E2E_SKIP_BUILD !== '1') build()
  await up()

  const playwright = join(E2E_DIR, 'node_modules', '@playwright', 'test', 'cli.js')
  if (phase === 'instance') {
    // The instance tests sign in as the first administrator, whom the "setup" project of the main phase creates: do that once up front
    console.log('[e2e] creating the first administrator (project setup of the main phase)')
    const setup = spawnSync(process.execPath, [playwright, 'test', '--project=setup', '--reporter=line'], { cwd: E2E_DIR, stdio: 'inherit', env: { ...process.env, E2E_PHASE: 'main' } })
    if (setup.status !== 0) throw new Error('The setup project failed; see the output above.')
  }
  const port = await freePort()
  console.log(`[e2e] starting UI mode (phase ${phase}) on 127.0.0.1:${port}`)
  const child = spawn(process.execPath, [playwright, 'test', '--ui', '--ui-host=127.0.0.1', `--ui-port=${port}`, ...passThrough], {
    cwd: E2E_DIR,
    // stdin stays open as a pipe: Playwright stops when it closes, so UI mode never outlives this script
    stdio: ['pipe', 'pipe', 'inherit'],
    // The signal that a program is not run by a person at a terminal makes Playwright skip opening a browser tab on this machine
    env: { ...process.env, E2E_PHASE: phase, COPILOT_CLI: '1' },
  })
  child.stdout.on('data', (chunk: Buffer) => {
    const text = chunk.toString()
    const match = /Listening on (http:\/\/\S+)/.exec(text)
    if (match) console.log(`\n[e2e] UI mode is ready. Open in a browser: ${match[1]}\n[e2e] Ctrl+C stops it and tears the stack down.`)
    else process.stdout.write(text)
  })
  for (const signal of ['SIGINT', 'SIGTERM', 'SIGBREAK', 'SIGHUP'] as const) process.on(signal, () => child.kill('SIGINT'))
  exitCode = await new Promise<number>((resolve) => {
    child.on('exit', (code) => resolve(code ?? 1))
    child.on('error', () => resolve(1))
  })
}

try {
  await main()
} catch (error) {
  console.error(`[e2e] ${error instanceof Error ? error.message : String(error)}`)
  exitCode = 1
} finally {
  await down()
}
process.exit(exitCode === 130 ? 0 : exitCode)
