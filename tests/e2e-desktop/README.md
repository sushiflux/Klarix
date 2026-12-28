# End-to-end tests of the Windows program

Playwright drives the **real program window** of `Klarix.exe` (WebView2) through its DevTools connection. Separate from `tests/e2e`
(which tests the server edition in a browser): the program has its own shell, its own data folder and its own life cycle.

## Run

```powershell
.\scripts\test-desktop-e2e.ps1                    # builds the program folder (not packed, nothing installed), then runs every spec
.\scripts\test-desktop-e2e.ps1 -SkipBuild         # reuse the program folder of the last run (artifacts\desktop-e2e\publish)
.\scripts\test-desktop-e2e.ps1 06-close.spec.ts   # one spec
.\scripts\test-desktop-e2e.ps1 -Exe D:\x\Klarix.exe   # a program folder you built yourself
```

or by hand, with a built folder (`deploy\windows_desktop\build.ps1 -Tag v2026.12.14.0.1-nightly -NoPack`; a build **with** a channel tag, so
the Updates card says "this copy is not installed" instead of "development version"):

```powershell
cd tests\e2e-desktop
npm ci
$env:E2E_DESKTOP_EXE = '<folder>\publish\Klarix.exe'
npm run desktop          # = playwright test
```

Needs Windows 11 (WebView2 runtime), Node.js 24+, a **second monitor** (without one nothing starts: the program refuses to open its window
on the main screen), and for the build the .NET SDK. `E2E_MONITOR=\\.\DISPLAY3` picks the monitor; default is the largest landscape monitor
that is not the main one.

## What it does and what it never does

- Every spec file starts its own program with a **fresh temporary data folder** (`%TEMP%\klarix-desk-*`, removed afterwards; the program
  refuses a folder under `%LOCALAPPDATA%\SushiFlux`). The specs of a file run one after the other on that program.
- The window is the program's **inactive test window** (`KLARIX_TEST_WINDOW=inactive` + `KLARIX_DEV_MONITOR`): on the second monitor, never
  activated, no taskbar button. A build without that string is refused.
- **Focus guard:** `scripts/watch.ps1` is a read-only watcher; it logs every change of the foreground window and the windows and processes
  of the program's tree. Every step runs inside `step()` (`support/suite.ts`): if the foreground moved to a window of the program during it, the
  step fails with the window that took it. The global teardown fails the run on any such change and prints the totals.
- Never touches the clipboard (no copy button is clicked), never starts a browser (the test run of the program writes every address it would have
  opened into its log instead, and `10-external-links` reads that), never runs a Setup.exe, never installs.
- The remote-debugging connection exists only because the suite asks for it (`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`): the program honours that and
  other WebView2 overrides only in a test run (inactive test window together with its own data folder) or a development run; a normal run removes them.
  `11-start-unattached` starts the program without it and proves from the log that the UI shows by itself.
  Only processes started by the suite are ever ended.
- Update download and apply need an installed copy and are covered by the Velopack tests, not here.
- Not done on purpose: the real activation of the window by a second start in a normal run (it would take the focus). A minimised window is restored
  without activation in the test run (the test window never takes the focus).

## Specs (one case each, see the header of each file)

| File | Case |
|---|---|
| `01-first-start` | empty data folder: first-account setup without a code, administrator signed in, shell, title bar, no word "server" |
| `02-users` | administrator creates a second user, signs out, the user signs in and sees nothing of the administration |
| `03-passkeys-hidden` | no passkey button, no passkey section, version flag and endpoints say so |
| `04-admin-program` | tab "Programm" (no "Server"), data/log folder = the temp folder, Updates card "not installed" without an error |
| `05-window-buttons` | minimise and restore, maximise and restore, checked against the real window |
| `06-close` | close button: process ends fast, no helper left, lock file and port free, a new start works |
| `07-restart` | same data folder: data, stable address, DPAPI secrets read back (old token still valid), sign-in |
| `08-second-instance` | second start ends, one window and one program remain |
| `09-smoke` | `Klarix.exe --smoke` exits 0 |
| `10-external-links` | a click on the manual link is exactly one logged external open and the window stays; `window.open` from a script without a gesture is blocked |
| `11-start-unattached` | a start with no DevTools connection shows the UI by itself (log: interface loaded, no `KLX-DESK-START-02`) |
| `12-foreign-data-folder` | a data folder with a foreign file: the program and `--smoke` refuse it (`KLX-DESK-DATA-03`, exit code 1), the folder stays as it was; the way out the dialog describes works, keys included |


## Files

`playwright.config.ts` (one worker, serial), `scripts/global-setup.ts` / `global-teardown.ts` (monitor, watcher, totals),
`scripts/watch.ps1` (Win32 helper), `support/program.ts` (start with or without the DevTools connection, host log, teardown), `support/watcher.ts` (foreground and window
state, `guarded`, texts of the program's own dialogs), `support/suite.ts` (per-spec program, house rules: no native dialog, no uncaught page error), `support/ui.ts` (sign-in steps).
