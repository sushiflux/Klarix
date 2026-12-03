// Case 8: a second start of Klarix.exe on the same data folder hands over to the running program and ends: exactly one window and one running
// program remain, and the second start takes no focus, also when the window was minimised. (The real activation of a normal run is not
// exercised: it would take the focus.)
import { test } from '@playwright/test'
import { ADMIN } from '../support/config.ts'
import { Program } from '../support/program.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount, windowButton } from '../support/ui.ts'
import { mainWindow, visibleWindows } from '../support/watcher.ts'

test.describe.serial('second instance', () => {
  const suite = useProgram()

  /** Starts Klarix.exe on the running program's data folder: it must end by itself. */
  async function startSecond() {
    const second = await Program.start({ dataDir: suite.dataDir })
    const ended = await second.waitForExit(15_000)
    if (!ended) await second.kill()
    expect(ended, 'the second start ended by itself').toBe(true)
    expect(second.exitCode, 'exit code of the second start').toBe(0)
    return second
  }

  test('a second start ends and leaves exactly one window', async () => {
    const { page, program } = suite
    let before: ReturnType<typeof mainWindow>
    await step('the first program runs with one window', async () => {
      await createFirstAccount(page, ADMIN)
      await expect.poll(() => visibleWindows().length).toBe(1)
      before = mainWindow()
    })
    await step('the second start ends by itself', async () => {
      await startSecond()
    })
    await step('the first program still runs, with the same single window in the same place', async () => {
      expect(program.running).toBe(true)
      await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
      expect(visibleWindows()).toHaveLength(1)
      const now = mainWindow()!
      expect({ hwnd: now.hwnd, left: now.left, top: now.top, right: now.right, bottom: now.bottom, iconic: now.iconic }).toEqual({ hwnd: before!.hwnd, left: before!.left, top: before!.top, right: before!.right, bottom: before!.bottom, iconic: false })
    })
  })

  test('a second start while the window is minimised shows it again, without taking the focus', async () => {
    const { page, program } = suite
    await step('minimise the window with its button', async () => {
      await windowButton(page, 'minimize').click()
      await expect.poll(() => mainWindow()?.iconic).toBe(true)
    })
    await step('the second start ends by itself and the window is restored', async () => {
      await startSecond()
      await expect.poll(() => mainWindow()?.iconic, { message: 'the running program shows its window again' }).toBe(false)
      // the watcher's window list is a snapshot that can lag a moment behind the restore: poll it
      await expect.poll(() => visibleWindows().length, { message: 'exactly one visible window after the restore' }).toBe(1)
      expect(program.running).toBe(true)
    })
    await step('one program, one window, the page is alive', async () => {
      await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
      await expect(page.locator('html')).toHaveAttribute('data-window-maximized', 'false')
    })
  })
})
