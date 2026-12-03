# Klarix end-to-end suite

Playwright tests against the **real Release backend** (`dotnet publish -c Release`) with its own throwaway **SQLite file** (the app creates
`klarix.db` in a fresh data folder) and the **built frontend** (release channel, served by the backend itself). No Docker and no database server: the
browser is Playwright's own Chromium on this machine (the headless shell of the `@playwright/test` version in `package.json`, downloaded once by the
first run into `~/.cache/ms-playwright`, started by `scripts/browser.ts` through `playwright run-server`: one browser per test worker, its clipboard in memory,
so the real clipboard is never touched), headless; on a Windows desktop with a second monitor it is instead one visible window on that monitor (see "Watching the browser" below).
The few specs that seed what the product offers no way to do (a bank-synced booking, an unseen "What's new") write into that SQLite file with
`node:sqlite` (`support/db.ts`); everything else goes through the app.

The frontend is built with `vite build --mode e2e`: only that mode contains the update demo switch (`?updateDemo=<state>|gallery`) that
`specs/update-demo.spec.ts` drives; shipped builds never do. The backend is pointed at a release feed served by the proxy
(`UPDATE_API_BASE`, empty until a spec publishes an offer) and at a folder shared with a pretend updater (`KLARIX_UPDATE_DIR`);
`update-*.global.spec.ts` switch the detected platform through a reloaded `appsettings.Production.json` next to the published binaries and
play the updater by writing `updater.json` / `status.json` (`support/update.ts`).

## Run

```
npm ci                 # once, in tests/e2e (and in frontend/ for the build)
npm test               # build, fresh stack, both phases, tear down, report
npm test -- --grep layout        # arguments after -- go to Playwright (main phase; visible mode: then the headless phase for the narrowed specs that need it)
E2E_PHASE=instance npm test      # only the instance phase (settings of the whole instance)
E2E_SKIP_BUILD=1 npm test        # reuse the last build
```

From the repository root: `scripts\test-e2e.ps1` (Windows PowerShell 5.1 or newer) with the same options (`-SkipBuild`, `-Workers 2`, `-Headless`). What is no
parameter of the script goes to Playwright, with or without `--` in front: `.\scripts\test-e2e.ps1 update-demo.spec.ts`,
`.\scripts\test-e2e.ps1 -- --grep layout`, `.\scripts\test-e2e.ps1 -SkipBuild update-demo.spec.ts --grep hint` (a spec as a file name or with forward slashes).
Needs Node.js 26 and the .NET 11 SDK (nothing else; the first run downloads Chromium). Reports: `.run/report-main/index.html`, `.run/report-instance/index.html`, backend log `.run/backend.log`.

Iterating on one spec without a rebuild: `npm run stack:up`, then `npx playwright test --project=chromium --no-deps specs/<file>`, finally `npm run stack:down`.
The first administrator is created by the project `setup`; against a stack that already has it use `--no-deps`.

## Watching the tests live (UI mode)

```
npm run test:ui                   # same stack as npm test, Playwright UI mode for the main phase
npm run test:ui:instance          # the instance phase (the script creates the first administrator first)
E2E_SKIP_BUILD=1 npm run test:ui  # reuse the last build
```

The script starts the stack, serves Playwright's UI mode on `127.0.0.1` (a free port, never another interface) and prints the address.
Open it in a browser: there you start tests and follow every step (action list, DOM snapshots, screenshots, console, network).
The browser itself still runs headless (the one of the stack); UI mode shows each step, it is not a window of its own.
The address works as `127.0.0.1` or `localhost` only (other host names get 403). Ctrl+C, or closing UI mode, tears the stack down.
The two phases stay separate runs: the instance phase changes instance-wide settings and must not run next to the main phase.

## Watching the browser (visible mode)

On a Windows desktop with a second monitor, `npm test` (and `scripts\test-e2e.ps1`) runs the tests in **one real Chromium window on the second
monitor**, one test after the other, instead of in the headless browser. The window is opened once at the start of the run, is never
closed or reopened, and is driven like one application window. Same tests, same viewports, same locales, same stack.

```
npm test                          # visible by default on a Windows desktop with a second monitor
E2E_HEADLESS=1 npm test           # everything headless, no window (what CI does); scripts\test-e2e.ps1 -Headless
E2E_VISIBLE=1 npm test            # insist on visible: refuses to start where that cannot be done safely instead of falling back
E2E_SLOWMO=300 npm test           # visible, 300 ms after every action so steps can be followed; scripts\test-e2e.ps1 -SlowMo 300
E2E_FOREGROUND_STRICT=1 npm test  # also fail when the foreground changes for a reason other than the run (you switching programs)
```

CI, Linux, macOS and a machine with only one monitor use the headless browser (with one monitor and no explicit `E2E_VISIBLE=1` the run says so and
continues headless; with `E2E_VISIBLE=1` it stops: nothing is ever opened on the primary monitor). The pixel comparison (`pixel/`) is a
separate tool and not part of this run: it renders in the official Playwright Docker image for a fixed rendering environment and is the one place
that still needs Docker (it never needs a database).

**One window, tests one after another.**

- The browser is started once, outside the test workers (`scripts/visible/server.ts`, Playwright `launchServer`, loopback only, a free port), and the
  test workers attach to it. There is one worker. Playwright's *context reuse* (`reuseContext`) gives every test the same browser context and the same
  page, reset between tests: cookies, all storage, permissions, routes, init scripts, the fake clock, viewport, colour scheme and motion preference.
  The window is never closed: not between tests, not between the phases, not when a failed test makes Playwright start a new worker (the browser
  lives in the server, not in the worker).
- What cannot be reset belongs to the creation options of the context, and a different value would be a new context and so a new window. The
  language is the one such option the specs vary (`de-DE` or `en-GB`): `support/test.ts` takes it out of the creation options and applies it to the
  page of each test through the DevTools protocol (`Emulation.setLocaleOverride` and the `Accept-Language` of the user agent override, the commands
  Playwright itself uses for a context locale; detaching the session at the end of the test removes it). The base URL is the same for all visible specs.
- **Specs that cannot share the window run in the headless browser** as a last phase of the same run (phase `headless`, after `main` and `instance`; the
  browser window stays open and untouched meanwhile, no extra window opens). They are tagged `@headless` in their file, with the reason next to the tag:
  the specs that press a copy button (they write the real clipboard, see below) and the ones that need another origin than the shared context has
  (`update-demo.spec.ts` "the gallery", and the project `secure`, whose WebAuthn needs the origin `localhost`). The final report names them and how many
  tests ran there. A new spec that copies something gets the tag.
- **The real clipboard of the person at the machine is never touched.** In the visible browser `document.execCommand('copy')` and
  `navigator.clipboard.writeText` are replaced by functions that refuse, so a copy spec that was not tagged `@headless` fails with a message that says
  so, instead of overwriting the clipboard.

**The window never takes the focus.** The run is meant to be started while you work on the primary monitor.

- *Where:* the monitor named in the environment variable `E2E_MONITOR` (a device name such as `\\.\DISPLAY2`) when it exists and is not the
  primary monitor, otherwise the largest landscape monitor that is not the primary one (the largest other one when none is landscape). It is
  resolved before anything starts. The window sits at the top-left corner of that monitor and is as large as the viewport of the test needs (Playwright
  resizes it), never larger than the monitor. It is created far outside every monitor (`--window-position`) and put at its place before it is first
  shown, so it is never on the primary monitor, not even for a frame; the guard counts windows first seen there (must be 0).
- *Scale:* the browser runs with an **integer** device scale factor (`--force-device-scale-factor`, 1 or 2, the largest at which the largest viewport
  fits the monitor). A fractional factor makes Chromium snap CSS lengths to device pixels (a 48 px button measures 47.99 px). The page itself is
  unchanged: `devicePixelRatio` is 1 and every measurement in CSS pixels equals the headless one.
- *Who may take the foreground:* Windows lets only the process tree of the program you are working in take the foreground. The browser server is
  therefore started through WMI (`Win32_Process.Create`, no console, hidden) by `scripts/visible/desktop.ps1`; it is a child of the WMI host, not of the
  runner, and so is the Chromium it launches. The server ends the browser when the run is gone. Where the browser is started is one function
  (`startBrowserHost` in `scripts/visible/visible.ts`: start the window, return the endpoint the tests attach to); another host of the one window, for
  example a Windows program with an embedded WebView2 that is started with a remote debugging port, replaces that function and keeps the rest.
- *Window itself:* `scripts/visible/desktop.ps1` (action `agent`, one PowerShell process with a message loop and Win32 event hooks) gives the browser
  frame `WS_EX_NOACTIVATE` (a click never activates it) and `WS_EX_TOOLWINDOW` (no taskbar button) when it is created, before it is shown, and moves and
  sizes it with `SWP_NOACTIVATE`. It never calls `SetForegroundWindow`, `SetActiveWindow`, `SetFocus` or an activating `ShowWindow`; all input to the page
  goes through the DevTools protocol.
- *Foreground guard:* the same process reads the foreground window (read-only) at the start, on every change and every 25 ms. A change to a window
  of the run (the browser tree, the backend, the proxy) is a violation: the stop file is written, `scripts/run.ts` kills the whole run at once,
  cleans up and exits with code 3 and a clear message. `support/focus.ts` (an automatic fixture of `support/test.ts`) also checks the guard before
  and after every test; a missing or stale guard fails the test, because then nobody watches. Changes caused by other programs (you switching
  windows) are counted and reported, they do not stop the run unless `E2E_FOREGROUND_STRICT=1`.
- *Report:* at the end the run prints, per phase, the passed/failed counts, the specs that ran in the headless browser, and the guard's numbers: foreground
  changes caused by the run (must be 0), changes by other programs, and the number of browser windows opened (must be 1; the run fails otherwise).

Good to know:

- The browser is Playwright's own Chromium build for Windows (`chromium-<n>` of `npx playwright install --no-shell chromium`, the same Chromium
  version as the headless one; `scripts/run.ts` installs it when it is missing). It is not Edge or Chrome. It lives in `PLAYWRIGHT_BROWSERS_PATH` when that
  is set, otherwise in `.cache/ms-playwright` of the user's home folder, deliberately not in the Playwright default below AppData: a process inside a
  packaged (MSIX) app sees a different AppData than the browser server, which runs outside it, and Windows refuses to start `chrome.exe` through the
  redirected path (side-by-side error). A folder outside AppData looks the same to both.
- If the browser cannot be started, the run stops before the first test and says why (the log of the browser server, `.run/visible/server.log`, and the
  folder it looked in), instead of timing out.
- **One visible run at a time.** `.run/visible.lock` names the run that owns the window (the suite or a UI script of the update harness). A second
  visible run waits for it (up to `E2E_VISIBLE_WAIT_S` seconds, default 300, a message every 15 s) and then refuses; it never opens a second window and
  never touches the browser or the guard of the first. A lock of a process that is gone is ignored.
- The browser reaches the app as `host.docker.internal:5327` (the argument `--host-resolver-rules` maps the name to 127.0.0.1
  inside the browser, and `scripts/visible/hosts.cjs` does the same for the requests the server makes for the tests: `route.fetch`, `page.request`).
- The state of the guard and the log (`guard.log`, `server.log`) are in `.run/visible/`.
- `npm run test:ui` (Playwright UI mode) uses the headless browser of the stack. The update harness `tests/update-e2e/ui/*.mjs` uses the same visible mode
  (`ui/browser.mjs`: one window for the script); do not run them at the same time as the suite (they share `.run/visible/`).

## How it is built

| Part | What |
|---|---|
| `scripts/stack.ts` | `build` (vite build, dotnet publish into `.run/`), `up` (fresh data folder, backend on 127.0.0.1:5326 that creates its SQLite file there, proxy on 5327, headless browser on 5328), `down` |
| `scripts/proxy.ts` | tiny reverse proxy (the role of Caddy): turns the header `x-e2e-client-ip` into `X-Forwarded-For`, so every test has its own rate-limit bucket and the limiter stays on |
| `scripts/browser.ts` | the headless browser: installs Playwright's headless shell when missing, starts `playwright run-server --unsafe` on 127.0.0.1:5328 (the host name mapping reaches it as launch options of `playwright.config.ts`; `--unsafe` is what allows browser arguments, the server listens on loopback only) and ends it again |
| `scripts/run.ts` | `npm test`: build, stack, browser (headless or visible), phase `main`, phase `instance`, backend log check, tear down |
| `scripts/visible/` | visible mode: `visible.ts` (mode choice, monitor, layout, start/stop, `startBrowserHost`), `desktop.ps1` (monitor pick, WMI start, foreground guard and window handling), `server.ts` (the one browser, served to the workers), `hosts.cjs` |
| `fixtures/` | fixed `version.txt` and `CHANGELOG.md` copied next to the published binaries ("What's new" needs known content) |
| `support/test.ts` | test base: own client address per test, guard that fails on native dialogs and uncaught page errors, `newUser`, `signIn`, `asNewUser`, `asAdmin`, the foreground check of visible mode (`support/focus.ts`) |
| `support/api.ts`, `support/db.ts` | API client with step-up; direct SQL on the SQLite file (`node:sqlite`, `?` parameters, decimals as text, times as `YYYY-MM-DD HH:MM:SS.fff`) only for what the product cannot do (bank-synced bookings, "unseen" What's new) |
| `support/layout.ts`, `support/contrast.ts` | "nothing moves" snapshots (`fontsLoaded`: measure only in the final font); WCAG contrast read from the live CSS |

Phases: **main** = project `setup` (first administrator through the setup code) then `chromium` (everything else, parallel, every test with its own user).
**instance** = tests that change settings of the whole instance (maintenance mode, module switches, announcement, password policy), alone, one worker, last.

Three details of the stack worth knowing:

- The backend runs with `FINTS_ALLOW_PRIVATE_HOSTS=true` (operator switch for a bank test server): the bank specs point a connection at `https://127.0.0.1:1/fints`, which the SSRF protection would otherwise refuse with `bank.url_not_allowed`. The cloud metadata address stays refused even with the switch, which `specs/security.spec.ts` uses to test the refusal against the real server.
- WebAuthn needs a secure context, and `http://host.docker.internal` is none. Specs named `*.secure.spec.ts` run in the project `secure`, which uses `http://localhost:5327` (the browser runs on this machine, so localhost is the host itself; an IP address such as 127.0.0.1 is a secure context too, but the browser refuses it as a WebAuthn relying party ID with "This is an invalid domain") and answers the browser's ceremony with Chromium's virtual authenticator (CDP `WebAuthn.*`).
- TOTP codes are computed in the test (`support/totp.ts`, RFC 6238). The server accepts a step only within one step of its own clock and never twice, so a test that needs several codes of one secret uses the steps -1, 0, +1 in that order after `waitForStepRoom()`. Expired access tokens are signed with the secret of the run (`support/jwt.ts`).

## Rules

- Never weaken a test to make it pass. A red test is a product bug (reported with the observed behaviour) or a wrong test (fixed, with the reason).
- No fixed sleeps; use auto-waiting and `expect` polling. Dates that matter use the fake clock (`page.clock`).
- Selectors: roles, labels, accessible names; the only structural hooks are `data-field-name` of the Field component and a few `cl-` classes of shared blocks.
- New form or new message: add a case to `specs/layout.spec.ts` (German and English, 1280 px and 360 px). New page: add it to `specs/pages.spec.ts`
  and the contrast sweep in `specs/contrast.spec.ts`.

## Pixel harness (`pixel/`)

A separate tool for refactors that must not change the look (the move to Tailwind): it photographs every screen of the **built app** and
compares the pictures byte for byte with a baseline. It does not use the e2e stack: the browser runs in the same Playwright image as a
one-off `docker run` with network `none` and a random container name, serves the dist on the container's own loopback and answers every
`/api` call from a frozen mock (`pixel/mock/demo-data.mjs` is a verbatim copy of the manual's mock, `pixel/mock/extensions.mjs` adds options;
all data invented). No host ports, so several worktrees can capture at the same time.

```
npm run pixel:build   -- --name <dist> [--ref <git ref>] [--mode development]    # vite build into .pixel/dist/<dist> (pinned version.txt)
npm run pixel:capture -- --dist <dist> --set <name> [--grep <re>] [--workers 6] [--dev-dist <dist>] [--coverage]
npm run pixel:compare -- <baselineSet> <currentSet> [--baseline-dir <abs path of a sets folder>]
npm run pixel:protect -- <set>        # baseline: read-only plus PROTECTED.json; never captured again
npm run pixel:coverage -- <set>       # CSS rules never matched: dead candidates and uncovered states
npm run pixel:list -- [--grep <re>]   # states of the catalogue
node pixel/amend.mjs <set> <source set> --states <re> --replace|--add [--note text]   # change a protected baseline, logged
```

Typical run for a styling change:

1. `npm run pixel:build -- --name current` builds the current sources into `.pixel/dist/current`.
2. `npm run pixel:capture -- --dist current --set current` photographs every state of the catalogue (add `--grep` for a subset while working).
3. `npm run pixel:compare -- <baselineSet> current` compares byte for byte. Any difference is a finding; fix the source, never the baseline.
4. A baseline is built once from the last version before the change (`pixel:build -- --name <dist> --ref <git ref>`), captured, then locked with `pixel:protect`.

Static tools next to the pictures (all `node pixel/run.mjs <command>` from `tests/e2e`, no browser needed):

- `csseq <distA> <distB>` compares the built CSS of two dists rule by rule; `csseq-flips` lists declarations whose winner in the cascade changed.
- `utilcheck <dist>` checks that the utility classes in the built CSS are exactly the ones the converted markup asks for (none missing, no stray ones).
- `keep-classes` fails when a `cl-` class that tests, scripts or the harness select by no longer appears in the source.
- `audit` lists, per element, which stylesheet rules match and which of them win only by order.

The harness has no tolerance and no masks: no threshold, no ignored regions. The few normalisations below are the only exceptions and are written into every report.

- **Catalogue** (`pixel/catalog.mjs`): every route and `?dialog=` state, overlays opened by a click, interaction states (hover, focus-visible),
  a breakpoint sweep at the exact edges of every media query, a motion-on subset and the developer console of a development build. Each page
  and dialog runs in 16 combinations: light/dark × Klassisch/Leicht × de/en × 1280×900/360×740. `--grep` matches ids and tags (`route:/goals`,
  `kind:dialog`, `block:seg`, `bp:900`, `status`, `crash`).
- **Determinism**: frozen date (`2026-11-26 10:00`, Europe/Berlin), reduced motion, device scale 1, one fresh page per state, all font faces
  loaded and checked, no open request, no running animation, and two consecutive screenshots must be byte-equal (else the state fails as
  unstable). Signed-in pages grow the window until `.cl-main` needs no scrolling; dialogs keep the fixed window (plus a second shot with a
  scrolling dialog body at its end).
- **Compare** (`pixel/compare.mjs`, `pngjs`): same states, same sizes, every RGBA byte equal; no threshold. Differences get a three-panel
  image (baseline | current | magenta on the dimmed baseline) under `.pixel/diff/<run>/` and a report `.pixel/reports/report-<run>.html|json`.
  A subset capture (`--grep`) is compared only for the states it contains. The compare refuses a baseline whose files do not match its manifest.
- **Computed styles** (`pixel/styles.mjs`): for pages and dialogs (four looks, de, 1280 px) every element's computed style and the forced
  `:hover`/`:focus-visible` look of every interactive element; compared with the short, documented normalisation list in `styles.mjs`.
- **Normalisations** (the only ones, listed in `CAPTURE_NORMALISATION` and `NORMALISE` of `styles.mjs` and in the `normalisation` field of every report): (1) dev console text:
  asset file hashes, `:line:col` and minified frame names of the component and raw stack become `/assets/<name>.js`, `:L:C` and `fn` while capturing, because they
  change with every build; lines, named and anonymous frames and tabs stay, so layout and styling are still compared. (2) style channel: overlay scrollbar tracks
  with `display:none` are not recorded (their registration and inline geometry are history, not look). (3) `box-shadow` zero layers (Tailwind). (4) compare, style channel:
  the element identity (tag plus classes) ignores Tailwind utility classes, read from the utilities layer of the dist under test (every class selector token there, escaped variant
  tokens included, minus every class that also occurs outside that layer); an added, dropped or renamed `cl-` or other class, a changed tag and a changed element count are still reported.
- **Determinism measures** (all found by measuring, each one removed a real source of two renderings of the same state): browser flag `--disable-partial-raster`; the boot
  of the app waits for all font faces and bundle images (injected into the served `index.html`, the same for every dist); `Math.random` is seeded; `full` pages
  are photographed after growing the window (Playwright's fullPage mode makes the segmented control flip); a 1 px resize before the picture; three equal pictures in a
  row and no overlay thumb on them; per-job watchdog. States with a look that ends by itself (`copy-done`, `cov-copy-failed`) are handled in the catalogue (stopped clock for
  the style channel, quick real-time shot with `verify`, or a lengthened timer).
- **Baseline changes**: a protected baseline is only changed with `pixel/amend.mjs` (replace the files of named states, or add new states; everything else stays byte for byte,
  old and new manifest sha256 are printed and logged in `.pixel/deviations.md`, "Baseline changes"). New states are captured from the frozen dist and added to A and B.
- **Canary**: `--canary <state id>` draws a 1 px outline into that state; the compare must report exactly its images and style files.
- Output: `tests/e2e/.pixel/` (git-ignored). A baseline is never regenerated or overwritten to absorb a difference.
