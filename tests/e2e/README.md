# Klarix end-to-end suite

Playwright tests against the **real Release backend** (`dotnet publish -c Release`), a **throwaway PostgreSQL** and the
**built frontend** (release channel, served by the backend itself). The browser runs in the official Playwright Docker image
(`mcr.microsoft.com/playwright:v<version>-noble`, the version of `@playwright/test` in `package.json`); the tests run on the host.

## Run

```
npm ci                 # once, in tests/e2e (and in frontend/ for the build)
npm test               # build, fresh stack, both phases, tear down, report
npm test -- --grep layout        # arguments after -- go to Playwright (main phase only)
E2E_PHASE=instance npm test      # only the instance phase (settings of the whole instance)
E2E_SKIP_BUILD=1 npm test        # reuse the last build
```

From the repository root: `scripts\test-e2e.ps1` (Windows PowerShell) with the same options (`-SkipBuild`, `-Workers 2`, `-- --grep x`).
Needs Docker, Node.js 26 and the .NET 11 SDK. Reports: `.run/report-main/index.html`, `.run/report-instance/index.html`, backend log `.run/backend.log`.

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
The browser itself still runs headless in the Playwright container; UI mode shows each step, it is not a window of its own.
The address works as `127.0.0.1` or `localhost` only (other host names get 403). Ctrl+C, or closing UI mode, tears the stack down.
The two phases stay separate runs: the instance phase changes instance-wide settings and must not run next to the main phase.

## How it is built

| Part | What |
|---|---|
| `scripts/stack.ts` | `build` (vite build, dotnet publish into `.run/`), `up` (PostgreSQL container on a free 127.0.0.1 port or the CI service, fresh data folder, backend on 127.0.0.1:5326, proxy on 5327, Playwright server on 5328), `down` |
| `scripts/proxy.ts` | tiny reverse proxy (the role of Caddy): turns the header `x-e2e-client-ip` into `X-Forwarded-For`, so every test has its own rate-limit bucket and the limiter stays on |
| `scripts/run.ts` | `npm test`: build, stack, phase `main`, phase `instance`, backend log check, tear down |
| `fixtures/` | fixed `version.txt` and `CHANGELOG.md` copied next to the published binaries ("What's new" needs known content) |
| `support/test.ts` | test base: own client address per test, guard that fails on native dialogs and uncaught page errors, `newUser`, `signIn`, `asNewUser`, `asAdmin` |
| `support/api.ts`, `support/db.ts` | API client with step-up; direct SQL only for what the product cannot do (bank-synced bookings, "unseen" What's new) |
| `support/layout.ts`, `support/contrast.ts` | "nothing moves" snapshots; WCAG contrast read from the live CSS |

Phases: **main** = project `setup` (first administrator through the setup code) then `chromium` (everything else, parallel, every test with its own user).
**instance** = tests that change settings of the whole instance (maintenance mode, module switches, announcement, password policy), alone, one worker, last.

Three details of the stack worth knowing:

- The backend runs with `FINTS_ALLOW_PRIVATE_HOSTS=true` (operator switch for a bank test server): the bank specs point a connection at `https://127.0.0.1:1/fints`, which the SSRF protection would otherwise refuse with `bank.url_not_allowed`. The cloud metadata address stays refused even with the switch, which `specs/security.spec.ts` uses to test the refusal against the real server.
- WebAuthn needs a secure context, and `http://host.docker.internal` is none. Specs named `*.secure.spec.ts` run in the project `secure`, which uses `http://localhost:5327` (a relay inside the Playwright container, `scripts/relay.ts`; on Linux, with the host network, localhost is the host itself; an IP address such as 127.0.0.1 is a secure context too, but the browser refuses it as a WebAuthn relying party ID with "This is an invalid domain") and answers the browser's ceremony with Chromium's virtual authenticator (CDP `WebAuthn.*`).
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
