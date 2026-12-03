// Case 11: a start nobody is attached to. Every other spec drives the program through its DevTools connection; a person's start has none. The window
// has to show the UI by itself: the page says "ready" and the program swaps its loading view for it, without any help from a debugger. Proven from the
// program's own log in its own data folder (no remote debugging, nothing attached).
import { test } from '@playwright/test'
import { Program } from '../support/program.ts'
import { expect, step, useProgram } from '../support/suite.ts'
import { mainWindow, visibleWindows } from '../support/watcher.ts'

test.describe.serial('start without a DevTools connection', () => {
  const suite = useProgram({ launch: false })

  test('the program shows its UI on its own, in a fresh data folder', async () => {
    let program: Program | undefined
    await step('start the program with nothing attached', async () => {
      program = await Program.start({ dataDir: suite.dataDir, remoteDebugging: false })
    })
    try {
      await step('the page reports ready and the window shows the UI', async () => {
        const started = program!
        await expect
          .poll(() => {
            const log = started.hostLog()
            const failure = /KLX-DESK-[A-Z]+-\d+[^\r\n]*/.exec(log)
            if (failure) throw new Error(`the start failed: ${failure[0]}\n${started.logTail()}`)
            if (!started.running) throw new Error(`the program ended (exit code ${started.exitCode})\n${started.logTail()}`)
            return log.includes('Oberfläche geladen')
          }, { message: 'the host log says the interface is loaded', timeout: 40_000, intervals: [250, 500, 1000] })
          .toBe(true)
        const log = started.hostLog()
        expect(log, 'the window was shown after the page said ready').toContain('Fenster gezeigt.')
        expect(log).not.toContain('KLX-DESK-START-02')
        expect(log).not.toContain('shell.ready nicht')
      })
      await step('one program window, on the chosen monitor, not minimised', async () => {
        expect(visibleWindows()).toHaveLength(1)
        expect(mainWindow()?.iconic).toBe(false)
      })
    } finally {
      await program?.kill()
    }
  })
})
