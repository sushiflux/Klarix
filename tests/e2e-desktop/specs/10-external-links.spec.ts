// Case 10: links that leave the program. A real click on the manual link (a user gesture) asks the default browser to open it, exactly once, and the
// window stays where it is; a script that opens a window on its own (no gesture) gets nothing. The test run never starts a browser: the program writes
// every address it would have opened into its log, and this spec reads that.
import { test } from '@playwright/test'
import { ADMIN } from '../support/config.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { createFirstAccount } from '../support/ui.ts'
import { visibleWindows } from '../support/watcher.ts'

test.describe.serial('links that leave the program', () => {
  const suite = useProgram()

  test('a click on the manual link opens it once in the default browser and the window stays', async () => {
    const { page, program } = suite
    let manualUrl = ''
    await step('first account, the manual link of the top bar', async () => {
      await createFirstAccount(page, ADMIN)
      const link = page.locator('a[data-hint="manual"]')
      await expect(link).toBeVisible()
      manualUrl = new URL((await link.getAttribute('href'))!, program.origin).href
      expect(manualUrl).toContain('/handbuch/')
    })
    await step('a real click: exactly one external open with the manual address', async () => {
      expect(program.externalOpens(), 'nothing was opened before the click').toEqual([])
      await page.locator('a[data-hint="manual"]').click()
      await expect.poll(() => program.externalOpens(), { message: 'the click is logged as an external open' }).toEqual([manualUrl])
    })
    await step('the window did not move on: same page, same origin, still one window', async () => {
      // A second line would be a double open; give it a moment to show up
      await page.waitForTimeout(1500)
      expect(program.externalOpens()).toEqual([manualUrl])
      expect(new URL(page.url()).origin).toBe(program.origin)
      expect(page.url()).not.toContain('/handbuch')
      expect(visibleWindows()).toHaveLength(1)
      await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
    })
  })

  test('a script that opens a window without a user gesture is blocked', async () => {
    const { page, program } = suite
    const baseline = program.externalOpens()
    const cdp = await page.context().newCDPSession(page)
    await step('no transient user activation is left from the earlier click', async () => {
      await page.reload()
      await expect(page.locator('html[data-shell="desktop"]')).toBeAttached()
      await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
      // Asked with a raw DevTools call without a gesture (Playwright's own evaluate counts as a gesture and would light the flag itself). A click
      // keeps the page "active" for a few seconds; a window opened in that time would count as the user's.
      await expect
        .poll(async () => (await cdp.send('Runtime.evaluate', { expression: 'navigator.userActivation.isActive', returnByValue: true, userGesture: false })).result.value, { timeout: 15_000 })
        .toBe(false)
    })
    await step('window.open from a script without a gesture: logged as blocked, nothing opened', async () => {
      // Raw DevTools evaluate with userGesture off (Playwright's own evaluate counts as a gesture)
      const result = await cdp.send('Runtime.evaluate', { expression: "window.open('https://example.org/'); 'done'", userGesture: false })
      expect(result.exceptionDetails).toBeUndefined()
      await expect.poll(() => program.hostLog(), { message: 'the program logs the blocked window' }).toContain('Neues Fenster blockiert: https://example.org/')
      await page.waitForTimeout(1000)
      expect(program.externalOpens(), 'no external open was logged').toEqual(baseline)
      expect(program.hostLog()).not.toContain('Extern geöffnet (Test): https://example.org')
    })
    await step('the window stays on its own origin', async () => {
      expect(new URL(page.url()).origin).toBe(program.origin)
      expect(visibleWindows()).toHaveLength(1)
      await expect(page.getByRole('button', { name: 'Abmelden' })).toBeVisible()
    })
    await step('the same call with a gesture does open (the check above can tell the two apart)', async () => {
      const result = await cdp.send('Runtime.evaluate', { expression: "window.open('https://example.net/'); 'done'", userGesture: true })
      expect(result.exceptionDetails).toBeUndefined()
      await expect.poll(() => program.externalOpens(), { message: 'a script call with a gesture is an open' }).toEqual([...baseline, 'https://example.net/'])
    })
    await cdp.detach()
  })
})
