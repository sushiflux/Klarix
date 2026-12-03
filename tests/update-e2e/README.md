# Update end-to-end test (real update of a Docker Compose installation)

Tests the one-click update the way a customer gets it: the shipped `deploy/compose/compose.yaml` runs an **old** version with the
updater enabled, a fake release list offers a **new** one, and the real app, updater and Docker do the update. The data is one SQLite file in the volume `data`; there is no database service. One scenario, `transition`, starts from the last release that ran on PostgreSQL. Nothing
is published anywhere: the images live in a throwaway registry on `127.0.0.1:5329`, the release list is a static file served on the
Compose network. All data is invented.

| Piece | What it is |
|---|---|
| `scripts/registry.sh` | local registry (`registry:3`) on 127.0.0.1:5329, hardened, loopback only |
| `scripts/build-images.sh` | builds the images from a scratch export of the source (the working tree by default, or `git archive` of a commit) and pushes them to that registry; `export` only makes the export |
| `compose.e2e.yml` | override on top of the shipped compose file: images from the registry, release list from the `feed` service, plain http allowed |
| `feed/feed.ts`, `scripts/feed.sh` | the fake GitHub releases list; scenarios `none`, `old-only`, `new`, `broken`, `chain2`, `chain3`, `newer`, `downgrade`, `legacy-only`, `transition` or any tag list |
| `scripts/drive.ts` | the API and Docker side of the scenario: setup with an authenticator secret, invented data, fingerprints (counts and checksums of the SQLite file through a throwaway Node container, or of PostgreSQL with `E2E_DB=postgres`), `digest` (the same counts and checksums from what the API returns, comparable across the move), install and wait, request files for the refusal cases, container facts |
| `ui/update-ui.mjs`, `ui/rollback-ui.mjs` | the browser side (Playwright from `tests/e2e`, in the container `klarix-upd-e2e-pw` on port 5328): one update through the pages, and the pages after a forced rollback |
| `ui/access-denied-ui.mjs`, `ui/failed-run-ui.mjs` | the pages for a different PUID/PGID (hint with its copy button, never pressed) and for any failed run such as `updater.interrupted` |
| `images/broken.Dockerfile` | "new" with the app listening on port 81: it migrates and never gets healthy, so the updater must roll back |
| `templates/UpdateE2eMarker.cs.template` | test-only EF migration for the SQLite model (a marker table) added to the exported copy of the "new" build, never to the repository |
| `scripts/stack.sh` | the test installation (project `klarix-upd-e2e`, app on 127.0.0.1:5323) |
| `scripts/teardown.sh` | removes the stack, its volumes and the scratch folder; `--registry` also the registry and its images |
| `scripts/check.sh` | checks that need no app images: compose files and hardening (no database service, the socket only in the updater), ports, registry, feed |
| `scripts/entrypoint-test.sh` | tests the updater image's entrypoint with a stub program |
| `scripts/app-entrypoint-test.sh [<updater-image>]` | tests the app's `entrypoint.sh` with a stub instead of the application: `/data` and `/update` are handed to PUID:PGID (also after a change, never through a link), and with the updater image the two services with equal new IDs start without a manual step |

## Versions and images

All three are nightly builds (the channel tag of the installation is `nightly`):

| Name | Version file | Image tag | Used for |
|---|---|---|---|
| old | `v2026.12.1` / `v2026.12.1.0.1` | `klarix:2026.12.1.0.1` and `klarix:nightly` | the installed version |
| new | `v2026.12.12` / `v2026.12.12.0.88` | `klarix:2026.12.12.0.88` | the update target; adds the marker migration |
| broken | `v2026.12.13` / `v2026.12.13.0.89` | `klarix:2026.12.13.0.89` | forced rollback (health timeout) |
| legacy | `v2026.12.13` / `v2026.12.13.0.80` (`LAST_POSTGRES_TAG` of `.github/workflows/ci.yml`) | `klarix:2026.12.13.0.80` and `klarix-updater:2026.12.13.0.80`, from `git archive` of that tag (`build-images.sh legacy`) | the installed version of the `transition` scenario: PostgreSQL, updater protocol 1 |
| trans | `v2026.12.20` / `v2026.12.20.0.100` | `klarix:2026.12.20.0.100` and `klarix-updater:2026.12.20.0.100` (`build-images.sh trans`) | the target of the `transition` scenario: the working tree with SQLite, updater protocol 2 |
| chain2, chain3 | `v2026.12.14.0.90`, `v2026.12.15.0.91` | `klarix:2026.12.14.0.90`, `:2026.12.15.0.91` (and the updater images) | updates in a row: old -> new -> chain2 -> chain3 (`build-images.sh chain`, `images/rebrand.Dockerfile`) |

The updater is built from the same commit twice (old and new version file): `klarix-updater:2026.12.1.0.1` and `:nightly`, and
`klarix-updater:2026.12.12.0.88`; the chain versions reuse the "new" updater with another `version.txt`. The scenario `downgrade` lists a build of the YEAR
before (`v2025.12.30.0.5`): the product orders by year and commit counter and ignores the month, so a tag of an earlier month of the same year with a
higher counter would be an upgrade (`feed/feed.test.ts` checks the test data against that order). The images carry the labels the updater checks (`org.opencontainers.image.version` and `.source`).

## Running it

Needs Docker (Compose v2.24 or newer), bash, git, tar, curl and Node 26 (the repository's version). On Windows use Git Bash.
Docker Desktop must already be running; the scripts never start it or open a window.

```sh
cd tests/update-e2e
bash scripts/check.sh                 # quick checks, no images needed
bash scripts/build-images.sh          # builds old, new, broken and the updater (several minutes, one build at a time)
bash scripts/build-images.sh legacy   # only for the transition scenario: the last PostgreSQL release (needs its tag in the clone)
bash scripts/build-images.sh trans    # only for the transition scenario: the working tree under a version above it
bash scripts/stack.sh up              # the old version on http://127.0.0.1:5323 with the updater, the feed offers "new"
# ... drive the update through the UI or the API ...
bash scripts/feed.sh set broken       # the feed now offers the broken build
bash scripts/stack.sh logs updater
bash scripts/teardown.sh              # remove the stack, its volumes, the scratch folder
bash scripts/teardown.sh --registry   # additionally the registry and every pushed image
```

* **What is built.** `E2E_SOURCE_REF` selects the source of the scratch export (`.run/src-<name>`); the compose file of the stack comes
  from the same export.
  * `worktree` (the default, for local runs): exactly the tracked files plus the untracked files that git does not ignore, as they are on
    disk, so uncommitted work is tested. Git is only asked for the list (`git ls-files -co --exclude-standard`): nothing is stashed,
    committed or staged, the index is never touched. private folders, `.env`, secrets, `node_modules` and build output never get in; a
    private-looking file that git does not ignore stops the script. The image label `org.opencontainers.image.revision` reads
    `<HEAD>-worktree`.
  * `HEAD`, a tag or any commit (for CI and for a reproducible run): `git archive` of that commit, nothing from the working tree.
  `bash scripts/build-images.sh export` makes only the export (no registry, no build) to look at what would be built.
* **No executable bit needed.** Every script calls the others through `bash`, so a checkout on Linux without the bit works; the
  updater's `entrypoint.sh` gets its mode in the Dockerfile.
* **Ports.** Registry 127.0.0.1:5329 (`E2E_REGISTRY_PORT`), app 127.0.0.1:5323 (`E2E_APP_PORT`). Both are checked with a real
  connect; a foreign holder stops the script with a message. Nothing else is published, not even the feed.
* **Setup code.** The first start of the app writes it to the log: `bash scripts/stack.sh logs klarix` (line "Ersteinrichtung offen").
* **Feed scenarios during a test.** `feed.sh set <scenario>` replaces the list atomically. `newer` lists a build above "new" (the
  update target is then outdated), `downgrade` lists one below the installed version.
* **Several compose files.** The stack runs from `compose.yaml` and `compose.e2e.yml` in `tests/update-e2e/.run/project`; both
  files are named in the Compose labels of the app container, and the updater has to pass every one of them when it recreates the app.
  The stack's `.env` also sets `COMPOSE_FILE`, so plain `docker compose` in that folder behaves the same.
* **Unit tests of the feed:** `node --test tests/update-e2e/feed/` (also run by the CI job "Tests").

## Docker Desktop on Windows

Compose records the Windows folder as the project's working directory, and the updater's self-replacement needs a Linux host path without spaces
(it is skipped with a log line otherwise, a documented limit). To test the whole flow on such a machine set `E2E_WORK` to a folder without spaces whose
name contains `klarix-upd-e2e` (for example under the user's temp folder) and `E2E_LINUX_PATHS=1`: `stack.sh up` then runs Compose from a throwaway
container with the folder given as `/run/desktop/mnt/host/<drive>/...`, so the containers carry the labels a Linux host produces, and the stack's `.env`
names the Docker socket the way Docker Desktop reports it (`DOCKER_SOCKET=/run/host-services/docker.proxy.sock`; with the default path the updater's mount
comparison sees a difference and gives up replacing itself). `stack.sh lcompose ...` runs any Compose command that creates containers the same way
(`E2E_HELPER_ENV="PUID=1001 PGID=1001"` sets variables for that one call), `stack.sh reset-images` puts the old channel images back after an update.
`check.sh` never deletes a registry that already holds images.

## Browser of the UI scripts

`ui/browser.mjs` opens exactly one visible window on the second monitor (same rules and guard as the main suite, see `tests/e2e/README.md`, "Watching the browser"), or the Playwright container with `E2E_HEADLESS=1`. `E2E_SYSTEM_CHROME=1` runs that window with the installed Google Chrome through a junction (`C:\Program Files\Google\Chrome\Application`, or `E2E_SYSTEM_CHROME_DIR`) for a machine where Playwright's own Chromium does not start (Windows: "invalid side-by-side configuration"). Remove that junction with `cmd /c rmdir`, never with a recursive delete. `stubClipboard(context)` keeps a page from writing the real clipboard: the copy button only records its text in `window.__copied`.

## What it never touches

Everything created here is named `klarix-upd-e2e*` (project, containers, volumes, networks, image tags `localhost:5329/klarix*`).
`teardown.sh` selects by the project label and that prefix and prints the volumes it is about to delete before it deletes them.
The dev stack (project `klarix`, ports 5320 to 5322), the standing end-to-end stack (5326 to 5328) and every `fluxo-pgdata*` volume
are never matched. Nothing is pushed to any registry except the local one.

## The scenario this harness is built for

1. Stack on "old" with the updater, feed offers "new"; set up an admin (with TOTP) and invent a few accounts and transactions (`drive.ts setup`, `seed`).
2. UI: update slot, update window, "Aktualisieren", confirmation, second factor; the page reconnects after the restart and shows the
   result. Check version, row counts and checksums (`drive.ts fingerprint`), the marker table and its history row, the backup file `klarix-<from>-to-<to>-<time>.db` with its `.sha256` in the
   backup folder, the image ID of the running container, the activity log, that no `klarix.db.rollback.tmp` and no `klarix.db.failed-*` is left
   and that no database helper container of the updater remains (`drive.ts fingerprint` lists `files` and `helpers`; `helpers` must be empty).
3. Reset to "old", `feed.sh set broken`, install: `rolled_back`, old version running, marker table and history row gone, data as before (the backup file was put back as `klarix.db`),
   `klarix.db.failed-<yyyyMMddHHmmss>` (and its `-wal`/`-shm` if there were any) kept next to it, no `klarix.db.rollback.tmp`, channel tag back on the old image.
   The run shows `databaseRestored: true` and a `backupFile` that ends in `.db` with its `.sha256` next to it (`drive.ts wait` prints both).
4. Refusals (replayed id, expired request, target not in the feed, downgrade, relative bind mount) change nothing.
5. Kill the updater during the backup verification; after its restart the run is `interrupted` and the app runs the old version.
6. `teardown.sh`.

### Scenario `transition`: from the last PostgreSQL release to the first SQLite release

Not run by CI (it needs Docker with the registry and takes several minutes); run it before a Nightly that changes the move. The updater of
protocol 2 exists (`updater/`), but this scenario has never run: nothing below has been executed yet.

1. `bash scripts/build-images.sh legacy` and `trans`; `E2E_STACK=legacy bash scripts/stack.sh up`: the old stack with its postgres service and its
   updater (protocol 1), pinned to the legacy version; the feed serves `transition` (target above the legacy tag).
2. `E2E_DB=postgres node scripts/drive.ts setup`, then `E2E_DB=postgres node scripts/drive.ts seed`, `fingerprint before` and `digest before`.
3. Update by click (UI or `drive.ts install v2026.12.20.0.100-nightly`, `wait`). The OLD updater does it unchanged: `pg_dump`, check, start the new app
   (it moves the data), health, then it replaces itself by the new updater. Expected: run `succeeded`; the app log has `Übernahme abgeschlossen und geprüft`;
   `drive.ts digest after` equals `digest before` (same counts and checksums through the API); `fingerprint after` (now on SQLite, so without `E2E_DB`)
   lists `klarix.db` and `klarix-database.json` and no `klarix.db.failed-*`, and `helpers` is empty; the updater container runs the new image and its heartbeat
   (`drive.ts facts`) says `"protocol": 2`; the PostgreSQL volume is unchanged (row counts as before). The last status file of the old updater has schema 1:
   `drive.ts api GET /api/updates/run` must still show it as a finished run (the app reads schema 1 and 2).
4. Forced fallback: repeat from step 1 with `E2E_BROKEN_BASE_ID=v2026.12.20.0.100 bash scripts/build-images.sh broken` (the broken image on top of `trans`; rebuild the normal one with `build-images.sh broken` afterwards) and `feed.sh set transition-broken`: the old updater swaps PostgreSQL back and
   starts the old version; `klarix.db` of the failed attempt stays in the data volume. Write through the old version (a new booking), then update again: the new app compares
   PostgreSQL with the state of the move and, because the first attempt never served a request (`firstStartCompletedAt` empty), moves the data again automatically and keeps the earlier file;
   after a start that did serve requests it refuses with the explanation instead.
5. `teardown.sh` (the legacy and the current stack never share a project folder; the next `up` of the other kind refuses until then).

## What the updater program has to provide for this to run

The harness assumes, and states here so the program can be checked against it: the executable is `/app/klarix-updater` with the commands
`run`, `healthcheck`, `probe-reboot`; it reads `UPDATE_API_BASE`, `UPDATE_REPOSITORY`, `KLARIX_UPDATE_SOURCE_ALLOW_HTTP` and
`UPDATER_IMAGE_REPOSITORY` like the app does (the updater image is then `<repository>-updater`); it takes the compose files from the
`com.docker.compose.project.config_files` label (a comma-separated list of host paths) by their file names inside `/project`.
