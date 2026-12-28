// The reading side of scripts/watch.ps1: the foreground log, the state file (windows and processes of the program's tree) and the foreground guard
// around test steps. Everything here only reads files; the watcher itself only reads the window system (it never activates or moves anything).
import { spawnSync } from 'node:child_process'
import { appendFileSync, readFileSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { expect } from '@playwright/test'
import { SUITE_DIR, runEnv } from './config.ts'

export interface WinInfo {
  hwnd: string
  pid: number
  exe: string
  class: string
  title: string
  own: boolean
  visible: boolean
  iconic: boolean
  zoomed: boolean
  exStyle: number
  left: number
  top: number
  right: number
  bottom: number
  monitor: string
}

interface WatchState {
  t: number
  foreground: WinInfo
  windows: WinInfo[]
  tree: { pid: number; ppid: number; exe: string }[]
}

export interface ForegroundEntry extends WinInfo {
  t: number
}

export const WS_EX_NOACTIVATE = 0x08000000
export const WS_EX_TOOLWINDOW = 0x00000080

export function readState(): WatchState | null {
  const { state } = runEnv()
  // The helper replaces the file (delete + move): a read may meet the gap or a half-visible file; the poll that calls this retries
  for (let attempt = 0; attempt < 3; attempt++) {
    try {
      if (!existsSync(state)) return null
      return JSON.parse(readFileSync(state, 'utf8')) as WatchState
    } catch {
      /* try again */
    }
  }
  return null
}

export function readForegroundLog(): ForegroundEntry[] {
  const { focusLog } = runEnv()
  if (!existsSync(focusLog)) return []
  return readFileSync(focusLog, 'utf8')
    .split('\n')
    .filter((line) => line.trim() !== '')
    .map((line) => JSON.parse(line) as ForegroundEntry)
}

/** Registers a process of the program under test: its windows and every child process (msedgewebview2.exe) belong to "the program". */
export function addRoot(pid: number) {
  appendFileSync(runEnv().roots, `${pid}\n`)
}

/** Tells the watcher that a process of the suite has ended: its number may be reused by an unrelated process, which must not count as the program. */
export function endRoot(pid: number) {
  appendFileSync(runEnv().roots, `-${pid}
`)
}

/** The visible top-level windows of the program's process tree. */
export function visibleWindows(): WinInfo[] {
  return (readState()?.windows ?? []).filter((w) => w.visible)
}

/** Live processes of the program's tree (the program itself and its WebView2 helpers). */
export function liveTree(): { pid: number; ppid: number; exe: string }[] {
  return readState()?.tree ?? []
}

/** Waits until the helper has written a state newer than `since` (every foreground change before `since` is in the log by then). */
async function stateAfter(since: number) {
  await expect.poll(() => (readState()?.t ?? 0) >= since, { message: 'the foreground watcher is not writing its state file', timeout: 10_000 }).toBe(true)
}

function describe(e: Pick<WinInfo, 'hwnd' | 'pid' | 'exe' | 'title'>) {
  return `${e.exe || '?'} (pid ${e.pid}, ${e.hwnd}) "${e.title}"`
}

export interface FocusResult {
  ownChanges: ForegroundEntry[]
  otherChanges: number
}

/**
 * Runs one step and checks the foreground around it: the foreground window before and after is recorded, and no change of it to a window of the
 * program's own process tree may happen while the step runs (that would mean the program took the focus). Changes to other windows (the person
 * at the PC working) are only counted. A violation fails the step with the window that took the focus.
 */
export async function guarded<T>(name: string, fn: () => Promise<T>): Promise<T> {
  const t0 = Date.now()
  const before = readState()?.foreground
  let result: T
  let failure: unknown
  try {
    result = await fn()
  } catch (error) {
    failure = error
  }
  const t1 = Date.now()
  await stateAfter(t1)
  const after = readState()?.foreground
  const changes = readForegroundLog().filter((e) => e.t >= t0 - 20 && e.t <= t1 + 20)
  const own = changes.filter((e) => e.own)
  appendFileSync(
    runEnv().stepLog,
    JSON.stringify({ step: name, t0, t1, ms: t1 - t0, before: before && { pid: before.pid, exe: before.exe, title: before.title }, after: after && { pid: after.pid, exe: after.exe, title: after.title }, ownChanges: own.length, otherChanges: changes.length - own.length }) + '\n',
  )
  if (own.length > 0) {
    throw new Error(`Focus taken by the program in step "${name}": the foreground moved to ${own.map(describe).join('; ')} (before: ${before ? describe(before) : 'unknown'}).`)
  }
  if (failure) throw failure
  return result!
}

/** The program's one visible window right now (undefined when there is none or the helper has not seen it yet). */
export function mainWindow(): WinInfo | undefined {
  const windows = visibleWindows()
  return windows.length === 1 ? windows[0] : undefined
}

/** One action of the helper script on a window of the program; the script is the only place that touches a window, and it never activates one. */
function windowAction(action: 'restore' | 'texts' | 'close', hwnd: string): string {
  const result = spawnSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', join(SUITE_DIR, 'scripts', 'watch.ps1'), '-Action', action, '-Hwnd', hwnd], { encoding: 'utf8', windowsHide: true })
  if (result.status !== 0) throw new Error(`${action} of ${hwnd} failed: ${result.stderr}`)
  return result.stdout
}

/** Shows a minimised window again without activating it. The test windows have no taskbar button, so this stands in for the click on it. */
export function restoreWithoutActivation(hwnd: string) {
  windowAction('restore', hwnd)
}

/** The texts of all controls of a native window of the program (its error dialog is no web page). */
export function controlTexts(hwnd: string): string[] {
  return JSON.parse(windowAction('texts', hwnd)) as string[]
}

/** Asks a native window of the program to close, like its close button. */
export function closeWindow(hwnd: string) {
  windowAction('close', hwnd)
}

/** The bounds of the monitor the run's window belongs on (physical pixels). */
export function runEnvMonitorRect(): { left: number; top: number; right: number; bottom: number } {
  return JSON.parse(process.env.E2E_DESKTOP_MONITOR_RECT ?? '{}')
}

/** The device name of the monitor the run's window belongs on. */
export function runEnvMonitor(): string {
  return runEnv().monitor
}
