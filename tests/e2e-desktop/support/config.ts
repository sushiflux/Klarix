// Fixed names and paths of the desktop suite. Everything that depends on the machine comes from the environment or from the global setup.
import { existsSync, readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'

export const SUITE_DIR = resolve(import.meta.dirname, '..')
export const REPO = resolve(SUITE_DIR, '..', '..')

/** The program under test: a published folder (deploy/windows_desktop/build.ps1 -NoPack), default artifacts/desktop/publish. */
export const EXE = resolve(process.env.E2E_DESKTOP_EXE ?? join(REPO, 'artifacts', 'desktop', 'publish', 'Klarix.exe'))

/** The first account of every fresh data folder (the program needs no setup code). */
export const ADMIN = { username: 'desk-admin', password: 'Desk-Admin-Pw-2026!' }
export const SECOND_USER = { username: 'desk-user', password: 'Desk-User-Pw-2026!' }

/** Run folder, monitor and the helper's files: written by the global setup into the environment, read by the workers. */
export function runEnv() {
  const dir = process.env.E2E_DESKTOP_RUN_DIR
  const monitor = process.env.E2E_DESKTOP_MONITOR
  if (!dir || !monitor) throw new Error('The desktop global setup did not run (E2E_DESKTOP_RUN_DIR / E2E_DESKTOP_MONITOR missing): start the suite with "npm run desktop".')
  return {
    dir,
    monitor,
    state: join(dir, 'state.json'),
    focusLog: join(dir, 'focus.log'),
    stepLog: join(dir, 'steps.log'),
    roots: join(dir, 'roots.txt'),
    stop: join(dir, 'stop.flag'),
  }
}

/** The test build string must be in the program: a build without it would open its window on the main screen. */
export function assertTestBuild(exe: string) {
  const dll = join(dirname(exe), 'Klarix.dll')
  if (!existsSync(exe) || !existsSync(dll)) throw new Error(`${exe} (and Klarix.dll next to it) not found: build the program first (scripts/test-desktop-e2e.ps1 does it) or set E2E_DESKTOP_EXE.`)
  // .NET stores string literals as UTF-16 in the assembly
  if (!readFileSync(dll).includes(Buffer.from('KLARIX_TEST_WINDOW', 'utf16le'))) {
    throw new Error(`${dll} does not know KLARIX_TEST_WINDOW: this build has no inactive test window and would take the focus. Refused.`)
  }
}
