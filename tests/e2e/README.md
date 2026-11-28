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
