// Case 6: closing with the title bar's close button ends the whole program quickly and cleanly: the process ends, no WebView2 helper is left,
// the data folder's lock file and the single-instance claim are released, the port is free again, the log says it ended.
import { existsSync, readFileSync, openSync, closeSync, readdirSync } from 'node:fs'
import { join } from 'node:path'
import { test } from '@playwright/test'
import { ADMIN } from '../support/config.ts'
import { Program, portIsFree } from '../support/program.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount, windowButton } from '../support/ui.ts'
import { liveTree, visibleWindows } from '../support/watcher.ts'

/** How long the program may take to end after the close button (its shutdown work is bounded at 60 s; a plain close needs a few seconds). */
const CLOSE_LIMIT_MS = 10_000

function lockIsHeld(file: string): boolean {
  try {
    closeSync(openSync(file, 'r'))
    return false
  } catch (error) {
    return ['EBUSY', 'EPERM', 'EACCES'].includes((error as NodeJS.ErrnoException).code ?? '')
  }
}

test.describe.serial('close', () => {
  const suite = useProgram()
  let port = 0
  let treeBefore: { pid: number; ppid: number; exe: string }[] = []

  test('the close button ends the program and releases everything', async () => {
    const { page, program } = suite
    const lockFile = join(suite.dataDir, 'klarix.lock')

    await step('signed in; the program holds its resources', async () => {
      await createFirstAccount(page, ADMIN)
      port = Number(new URL(program.origin).port)
      expect(port).toBeGreaterThan(1024)
      expect(await portIsFree(port), 'the program listens on its port').toBe(false)
      expect(existsSync(lockFile), 'lock file exists').toBe(true)
      expect(lockIsHeld(lockFile), 'lock file is held').toBe(true)
      treeBefore = liveTree()
      expect(treeBefore.some((p) => p.pid === program.pid)).toBe(true)
      expect(treeBefore.some((p) => /msedgewebview2/i.test(p.exe)), 'WebView2 helper processes exist').toBe(true)
      expect(visibleWindows()).toHaveLength(1)
    })

    let endedAfter = 0
    await step('"Schließen" ends the process within a few seconds', async () => {
      const started = Date.now()
      // The page disappears with the window: the click may not get its answer
      await windowButton(page, 'close').click({ timeout: 5000, noWaitAfter: true }).catch(() => {})
      const ended = await program.waitForExit(CLOSE_LIMIT_MS)
      endedAfter = Date.now() - started
      expect(ended, `the program is still running ${CLOSE_LIMIT_MS} ms after the close button`).toBe(true)
      expect(program.exitCode, 'exit code').toBe(0)
      test.info().annotations.push({ type: 'close duration', description: `${endedAfter} ms` })
      console.log(`[desktop e2e] close button to process end: ${endedAfter} ms`)
    })

    await step('no process of the program is left', async () => {
      await program.disconnect()
      await expect.poll(() => liveTree().map((p) => `${p.exe} ${p.pid} (parent ${p.ppid})`), { message: `processes of the program are still alive (tree before the close: ${JSON.stringify(treeBefore)})`, timeout: 10_000 }).toEqual([])
      expect(visibleWindows(), 'no window is left').toHaveLength(0)
    })

    await step('the lock file and the port are free', async () => {
      expect(lockIsHeld(lockFile), 'lock file is released').toBe(false)
      await expect.poll(() => portIsFree(port), { message: `port ${port} is free` }).toBe(true)
    })

    await step('the single-instance claim is released: a new start on the same data folder gets its window', async () => {
      // While the claim is held a new start hands over to the old one and ends; here it must come up with its own window
      const again = await Program.launch({ dataDir: suite.dataDir })
      try {
        expect(again.running).toBe(true)
        expect(visibleWindows()).toHaveLength(1)
        await expect(again.page.locator('html[data-shell="desktop"]')).toBeAttached()
      } finally {
        await again.kill()
      }
    })

    await step('the log says the program ended, the data is still there', async () => {
      const logs = join(suite.dataDir, 'logs')
      const text = readdirSync(logs).map((f) => readFileSync(join(logs, f), 'utf8')).join('\n')
      expect(text).toContain('Programm beendet.')
      expect(existsSync(join(suite.dataDir, 'klarix.db'))).toBe(true)
    })
  })
})
