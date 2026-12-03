// Before the run: refuse a build that could take the focus, pick the secondary monitor, start the read-only foreground watcher.
import { spawn, spawnSync } from 'node:child_process'
import { existsSync, mkdtempSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { EXE, SUITE_DIR, assertTestBuild } from '../support/config.ts'

export default async function globalSetup() {
  assertTestBuild(EXE)

  const script = join(SUITE_DIR, 'scripts', 'watch.ps1')
  const monitors = spawnSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', script, '-Action', 'monitors', '-PreferredMonitor', process.env.E2E_MONITOR ?? ''], { encoding: 'utf8', windowsHide: true })
  if (monitors.status === 3) throw new Error('There is no monitor besides the primary one: the program would have to open on the main screen, so nothing runs (the program refuses it as well).')
  if (monitors.status !== 0) throw new Error(`monitor query failed (${monitors.status}): ${monitors.stderr}`)
  const parsed = JSON.parse(monitors.stdout) as { chosen: string; monitors: { device: string; left: number; top: number; right: number; bottom: number }[] }
  const chosen = parsed.chosen
  process.env.E2E_DESKTOP_MONITOR_RECT = JSON.stringify(parsed.monitors.find((m) => m.device === chosen))

  const dir = mkdtempSync(join(tmpdir(), 'klarix-desk-run-'))
  const paths = { state: join(dir, 'state.json'), log: join(dir, 'focus.log'), roots: join(dir, 'roots.txt'), stop: join(dir, 'stop.flag') }
  writeFileSync(paths.roots, '')
  writeFileSync(paths.log, '')
  process.env.E2E_DESKTOP_RUN_DIR = dir
  process.env.E2E_DESKTOP_MONITOR = chosen

  const watcher = spawn('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', script, '-Action', 'watch', '-StateFile', paths.state, '-LogFile', paths.log, '-RootsFile', paths.roots, '-StopFile', paths.stop], { stdio: 'ignore', windowsHide: true })
  process.env.E2E_DESKTOP_WATCHER_PID = String(watcher.pid)
  const deadline = Date.now() + 30_000
  while (!existsSync(paths.state)) {
    if (watcher.exitCode !== null) throw new Error('the foreground watcher ended right after its start')
    if (Date.now() > deadline) throw new Error('the foreground watcher did not write its state within 30 s')
    await new Promise((done) => setTimeout(done, 100))
  }
  console.log(`[desktop e2e] program ${EXE}`)
  console.log(`[desktop e2e] window monitor ${chosen}, run folder ${dir}`)
}
