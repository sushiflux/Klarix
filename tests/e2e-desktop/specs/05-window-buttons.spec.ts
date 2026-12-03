// Case 5: the window buttons of the title bar drive the real window. Checked against the window system (minimised, maximised, size), not
// only against the page. Every step is guarded: none of them may take the focus.
import { test } from '@playwright/test'
import { ADMIN } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount, windowButton } from '../support/ui.ts'
import { mainWindow, restoreWithoutActivation, runEnvMonitor, runEnvMonitorRect, type WinInfo } from '../support/watcher.ts'

const size = (w: WinInfo) => ({ width: w.right - w.left, height: w.bottom - w.top })

test.describe.serial('window buttons', () => {
  const suite = useProgram()
  let normal: { width: number; height: number }

  test('minimise hides the window, restoring shows it again', async () => {
    const { page } = suite
    await step('signed in, the window is normal (not minimised, not maximised)', async () => {
      await createFirstAccount(page, ADMIN)
      await expect.poll(() => mainWindow() && !mainWindow()!.iconic && !mainWindow()!.zoomed).toBe(true)
      normal = size(mainWindow()!)
      await expect(page.locator('html')).toHaveAttribute('data-window-maximized', 'false')
    })
    await step('"Minimieren" minimises the real window', async () => {
      await windowButton(page, 'minimize').click()
      await expect.poll(() => mainWindow()?.iconic, { message: 'the window is minimised' }).toBe(true)
    })
    await step('the window is shown again without activation', async () => {
      restoreWithoutActivation(mainWindow()!.hwnd)
      await expect.poll(() => mainWindow()?.iconic, { message: 'the window is restored' }).toBe(false)
      expect(mainWindow()!.zoomed).toBe(false)
      expect(size(mainWindow()!)).toEqual(normal)
    })
    await step('the page is alive and still in the normal state', async () => {
      await expect(page.locator('html')).toHaveAttribute('data-window-maximized', 'false')
      await expect(windowButton(page, 'maximize')).toBeVisible()
      await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
    })
  })

  test('maximise and restore with the middle button', async () => {
    const { page } = suite
    await step('"Maximieren" maximises the real window onto its monitor', async () => {
      await windowButton(page, 'maximize').click()
      await expect.poll(() => mainWindow()?.zoomed, { message: 'the window is maximised' }).toBe(true)
      const window = mainWindow()!
      expect(window.monitor).toBe(runEnvMonitor())
      // the maximised window fills its monitor (the frame of a maximised window reaches at most 16 px beyond it, the taskbar may take some of the height)
      const monitor = runEnvMonitorRect()
      expect(window.left).toBeLessThanOrEqual(monitor.left + 1)
      expect(window.top).toBeLessThanOrEqual(monitor.top + 1)
      expect(window.right).toBeGreaterThanOrEqual(monitor.right - 1)
      expect(window.bottom).toBeGreaterThanOrEqual(monitor.bottom - 80)
      expect(window.left).toBeGreaterThanOrEqual(monitor.left - 16)
      expect(window.right).toBeLessThanOrEqual(monitor.right + 16)
    })
    await step('the page knows: attribute set, the button says "Verkleinern"', async () => {
      await expect(page.locator('html')).toHaveAttribute('data-window-maximized', 'true')
      await expect(windowButton(page, 'maximize')).toHaveAccessibleName('Verkleinern')
    })
    await step('the same button restores the earlier size', async () => {
      await windowButton(page, 'maximize').click()
      await expect.poll(() => mainWindow()?.zoomed, { message: 'the window is restored' }).toBe(false)
      expect(size(mainWindow()!)).toEqual(normal)
      await expect(page.locator('html')).toHaveAttribute('data-window-maximized', 'false')
      await expect(windowButton(page, 'maximize')).toHaveAccessibleName('Maximieren')
    })
  })
})
