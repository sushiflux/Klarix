// After the run: stop the watcher, end anything of the program that is still alive, and report the focus result of the whole run.
import { spawnSync } from 'node:child_process'
import { existsSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { isAlive } from '../support/program.ts'
import { readForegroundLog } from '../support/watcher.ts'

export default async function globalTeardown() {
  const dir = process.env.E2E_DESKTOP_RUN_DIR
  if (!dir) return
  const lines = readFileSync(join(dir, 'roots.txt'), 'utf8').split(/\r?\n/).filter(Boolean).map(Number)
  const ended = new Set(lines.filter((n) => n < 0).map((n) => -n))
  const roots = lines.filter((n) => n > 0)
  // The program must have ended in every test; a survivor is a leak of the suite (or a bug of the program) and is ended here, loudly
  // Only processes that never reported their end: the number of an ended one may belong to anything else by now
  const survivors = roots.filter((pid) => !ended.has(pid) && isAlive(pid))
  for (const pid of survivors) spawnSync('taskkill.exe', ['/PID', String(pid), '/T', '/F'], { windowsHide: true })

  const log = readForegroundLog()
  writeFileSync(join(dir, 'stop.flag'), 'stop')
  const watcherPid = Number(process.env.E2E_DESKTOP_WATCHER_PID)
  for (let i = 0; i < 50 && isAlive(watcherPid); i++) await new Promise((done) => setTimeout(done, 100))
  if (isAlive(watcherPid)) spawnSync('taskkill.exe', ['/PID', String(watcherPid), '/T', '/F'], { windowsHide: true })

  const own = log.filter((e) => e.own)
  // the first line is the reading at the start of the watcher, not a change
  const changes = Math.max(0, log.length - 1)
  const stepFile = join(dir, 'steps.log')
  const steps = existsSync(stepFile) ? readFileSync(stepFile, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l) as { step: string; ms: number; ownChanges: number; otherChanges: number }) : []
  console.log(`[desktop e2e] focus: ${steps.length} guarded steps, foreground changes during the run ${changes} (to the program: ${own.length}, to other windows: ${changes - own.length}); programs started ${roots.length}, still alive at the end ${survivors.length}`)
  for (const entry of own) console.log(`[desktop e2e] FOCUS TAKEN by ${entry.exe} (pid ${entry.pid}) "${entry.title}" at ${new Date(entry.t).toISOString()}`)
  rmSync(dir, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 })
  if (own.length > 0) throw new Error(`The program took the foreground ${own.length} time(s) during the run.`)
  if (survivors.length > 0) throw new Error(`${survivors.length} program process(es) were still running after the tests and were ended: ${survivors.join(', ')}`)
}
