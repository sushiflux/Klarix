#!/usr/bin/env bash
# Checks the parts of the harness that need neither the app images nor the updater program:
#   1. shell syntax of every script, unit tests of the feed generator
#   2. the shipped compose file and the test override (Compose config, hardening of every service, the socket only in the updater,
#      the backup sidecar: no port, no socket, its own host folder)
#   3. the local registry: start, push, pull by "localhost" and by "127.0.0.1", stop
#   4. the fake feed: start, serve a scenario, replace it atomically, content type
#   5. the backup sidecar of the shipped file against a real database: first dump, "unchanged" skip, dump after a change, retention,
#      the documented restore, privilege drop, refusal of PUID 0, prompt stop
# Uses its own Compose project (klarix-upd-e2e-chk), its own temp folder, and removes everything it started.
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker
need node
need curl

pass() { echo "  ok: $*"; }
fail() { echo "  FAILED: $*" >&2; failed=1; }
failed=0

chk_project="klarix-upd-e2e-chk"
tmp="$(mktemp -d)"
cleanup() {
  docker compose --project-name "$chk_project" down --volumes --remove-orphans >/dev/null 2>&1 || true
  rm -rf "$tmp"
}
trap cleanup EXIT

echo "1. scripts and feed generator"
for f in "$E2E_DIR"/scripts/*.sh; do bash -n "$f" && pass "syntax $(basename "$f")" || fail "syntax $f"; done
node --test "$(host_path "$E2E_DIR")/feed/" >/dev/null && pass "feed.test.ts" || fail "feed.test.ts"
# A checkout on Linux may lack the executable bit: every script calls the others through "bash", and the Dockerfile sets the bit itself.
if grep -nE '(^|[;&|(]|then|do) *"\$E2E_DIR/scripts/[a-z-]+\.sh"' "$E2E_DIR"/scripts/*.sh; then fail "a script is called without bash (lines above): it would need the executable bit"; else pass "no script needs the executable bit"; fi
# The ports of the port registry (update-e2e-app 5323, update-e2e-registry 5329), loopback only.
[ "$E2E_APP_PORT" = "5323" ] && [ "$E2E_REGISTRY_PORT" = "5329" ] && pass "ports: app 5323, registry 5329" || fail "ports are $E2E_APP_PORT / $E2E_REGISTRY_PORT (registry wants 5323 / 5329)"
grep -qF 'KLARIX_BIND=127.0.0.1' "$E2E_DIR/scripts/stack.sh" && grep -qF 'KLARIX_PORT=${E2E_APP_PORT}' "$E2E_DIR/scripts/stack.sh" && pass "stack .env binds the app to 127.0.0.1:${E2E_APP_PORT}" || fail "stack.sh does not bind the app to loopback"
grep -qF -- '-p "127.0.0.1:${E2E_REGISTRY_PORT}:5000"' "$E2E_DIR/scripts/registry.sh" && pass "registry is published on 127.0.0.1 only" || fail "registry.sh does not bind to loopback"

echo "2. compose files"
shipped="$ROOT/deploy/compose/compose.yaml"
override="$E2E_DIR/compose.e2e.yml"
export POSTGRES_PASSWORD="check-only-not-a-secret"
if env -u POSTGRES_PASSWORD docker compose -f "$(host_path "$shipped")" config >/dev/null 2>&1; then
  fail "the shipped file starts without POSTGRES_PASSWORD (it must stop with an error)"
elif no_password_message="$(env -u POSTGRES_PASSWORD docker compose -f "$(host_path "$shipped")" config 2>&1 || true)"; grep -q "POSTGRES_PASSWORD is not set" <<<"$no_password_message"; then
  pass "no password: stops with a clear message"
else
  fail "no clear message without a password"
fi
default_services="$(docker compose -f "$(host_path "$shipped")" config --services | sort | tr '\n' ' ')"
[ "$default_services" = "klarix postgres postgres-backup " ] && pass "default profile: $default_services" || fail "default profile services: $default_services"
profile_services="$(docker compose -f "$(host_path "$shipped")" --profile updater config --services | sort | tr '\n' ' ')"
[ "$profile_services" = "klarix postgres postgres-backup updater " ] && pass "profile updater: $profile_services" || fail "profile updater services: $profile_services"

merged="$(docker compose -f "$(host_path "$shipped")" -f "$(host_path "$override")" --profile updater config --format json)"
echo "$merged" | node -e '
const cfg = JSON.parse(require("fs").readFileSync(0, "utf8"));
const s = cfg.services; const problems = [];
const sock = (svc) => (svc.volumes || []).some((v) => (v.target || "") === "/var/run/docker.sock");
for (const name of ["klarix", "postgres", "postgres-backup", "updater", "feed"]) {
  const svc = s[name];
  if (!svc) { problems.push(name + " missing"); continue; }
  if (svc.read_only !== true) problems.push(name + ": root file system is not read-only");
  if (!(svc.security_opt || []).includes("no-new-privileges:true")) problems.push(name + ": no-new-privileges missing");
  if (!(svc.cap_drop || []).includes("ALL")) problems.push(name + ": cap_drop ALL missing");
  if (name !== "klarix" && svc.ports) problems.push(name + ": publishes a port");
  if (name !== "updater" && sock(svc)) problems.push(name + ": mounts the Docker socket");
}
if (!sock(s.updater)) problems.push("updater: no Docker socket");
// The backup sidecar: same image as the database (pg_dump must match the server), one host folder, never a Docker volume.
const bk = s["postgres-backup"];
if (bk) {
  if (bk.image !== s.postgres.image) problems.push("postgres-backup: image " + bk.image + " differs from the database image " + s.postgres.image);
  if ((bk.cap_add || []).slice().sort().join(",") !== "CHOWN,SETGID,SETUID") problems.push("postgres-backup caps: " + (bk.cap_add || []).join(","));
  const bv = bk.volumes || [];
  if (bv.length !== 1 || bv[0].type !== "bind" || bv[0].target !== "/backups") problems.push("postgres-backup must mount exactly one host folder at /backups: " + JSON.stringify(bv.map((v) => v.type + ":" + v.target)));
  if (!bk.healthcheck || !bk.healthcheck.test) problems.push("postgres-backup: no health check");
  if (!bk.depends_on || !bk.depends_on.postgres || bk.depends_on.postgres.condition !== "service_healthy") problems.push("postgres-backup does not wait for a healthy database");
  if (!(bk.environment || {}).PGPASSWORD) problems.push("postgres-backup: no PGPASSWORD");
  for (const v of (s.postgres.volumes || [])) if (v.target === "/backups") problems.push("the database mounts the backup folder");
  for (const v of (s.klarix.volumes || [])) if (v.target === "/backups") problems.push("the app mounts the backup folder");
}
const caps = (s.updater.cap_add || []).slice().sort().join(",");
// KILL is for the init process (init: true), the root PID 1, to pass "docker stop" on to the program that runs as PUID.
if (caps !== "CHOWN,KILL,SETGID,SETUID") problems.push("updater caps: " + caps);
if (s.updater.init !== true) problems.push("updater: init is not enabled (KILL is only justified for the init process)");
if (s.klarix.ports.length !== 1 || s.klarix.ports[0].host_ip !== "127.0.0.1") problems.push("app port is not loopback-only by default");
if (s.klarix.image !== "localhost:5329/klarix:nightly") problems.push("override image: " + s.klarix.image);
if (s.updater.image !== "localhost:5329/klarix-updater:nightly") problems.push("updater image: " + s.updater.image);
for (const k of Object.keys(s.klarix.volumes || [])) {
  const v = s.klarix.volumes[k];
  if (v.type !== "volume") problems.push("klarix mounts a " + v.type + " (named volumes only): " + v.target);
}
if (problems.length) { console.error(problems.join("\n")); process.exit(1); }
' && pass "merged config: hardening, socket only in the updater, no extra ports, named volumes only for the app, backup sidecar on its own host folder" || fail "merged config (see above)"

echo "3. registry"
# The registry volume holds every image scripts/build-images.sh pushed: a check must never delete them. When the volume exists before this check, the
# registry stays (the purge and the "port free again" checks are skipped, with a note); a registry this check starts itself is purged again.
keep_registry=0
if docker volume ls -q --filter "name=^${E2E_REGISTRY_VOLUME}$" | grep -q .; then keep_registry=1; fi
bash "$E2E_DIR/scripts/registry.sh" up
probe="${E2E_REGISTRY}/klarix-upd-e2e-probe:check"
reg_ports="$(docker inspect -f '{{json .NetworkSettings.Ports}}' "$E2E_REGISTRY_NAME")"
[ "$reg_ports" = '{"5000/tcp":[{"HostIp":"127.0.0.1","HostPort":"5329"}]}' ] && pass "running registry: 127.0.0.1:5329 and nothing else" || fail "registry ports: $reg_ports"
docker image inspect alpine:3.24 >/dev/null 2>&1 || docker pull -q alpine:3.24 >/dev/null
docker tag alpine:3.24 "$probe"
docker push "$probe" >/dev/null && pass "push to ${E2E_REGISTRY}" || fail "push"
docker image rm "$probe" >/dev/null
docker pull "$probe" >/dev/null 2>&1 && pass "pull by ${E2E_REGISTRY}" || fail "pull by ${E2E_REGISTRY}"
docker image rm "$probe" >/dev/null
via_ip="127.0.0.1:${E2E_REGISTRY_PORT}/klarix-upd-e2e-probe:check"
docker pull "$via_ip" >/dev/null 2>&1 && pass "pull by 127.0.0.1:${E2E_REGISTRY_PORT}" || fail "pull by 127.0.0.1:${E2E_REGISTRY_PORT}"
docker image rm "$via_ip" >/dev/null 2>&1 || true
# a second start while it runs is a no-op, a foreign holder is refused
bash "$E2E_DIR/scripts/registry.sh" up >/dev/null && pass "second 'up' is a no-op" || fail "second 'up'"
if [ "$keep_registry" = "1" ]; then
  info "the registry held images before this check: it stays (purge and free-port checks skipped; teardown.sh --registry removes it)"
else
  bash "$E2E_DIR/scripts/registry.sh" purge >/dev/null && pass "purge removes container and volume" || fail "purge"
  if port_taken "$E2E_REGISTRY_PORT"; then fail "port ${E2E_REGISTRY_PORT} still taken after purge"; else pass "port ${E2E_REGISTRY_PORT} free again"; fi
fi

echo "4. feed"
mkdir -p "$tmp/project"
cp "$shipped" "$tmp/project/compose.yaml"
cp "$override" "$tmp/project/compose.e2e.yml"
chk() { docker compose --project-name "$chk_project" --project-directory "$(host_path "$tmp/project")" \
  -f "$(host_path "$tmp/project")/compose.yaml" -f "$(host_path "$tmp/project")/compose.e2e.yml" "$@"; }
chk up -d --no-deps feed >/dev/null 2>&1 && pass "feed container started" || fail "feed container did not start"
for _ in $(seq 1 30); do
  fid="$(chk ps -q feed | head -1)"
  [ -n "$fid" ] && [ "$(docker inspect -f '{{.State.Health.Status}}' "$fid")" = "healthy" ] && break
  sleep 1
done
[ "$(docker inspect -f '{{.State.Health.Status}}' "$fid")" = "healthy" ] && pass "feed healthy" || fail "feed not healthy"
FEED_PROJECT="$chk_project" bash "$E2E_DIR/scripts/feed.sh" set new >/dev/null && pass "scenario 'new' written" || fail "feed.sh set new"
served="$(FEED_PROJECT="$chk_project" bash "$E2E_DIR/scripts/feed.sh" show)"
echo "$served" | node -e 'const l=JSON.parse(require("fs").readFileSync(0,"utf8")); if(l.length!==2||l[0].tag_name!=="v2026.12.12.0.88-nightly") process.exit(1)' \
  && pass "served list: newest first, 2 entries" || fail "served list is wrong"
ctype="$(docker exec "$fid" wget -S -q -O /dev/null "http://127.0.0.1:80/repos/sushiflux/Klarix/releases?per_page=30" 2>&1 | grep -i 'content-type' | tr -d '\r' || true)"
echo "$ctype" | grep -qi "application/json" && pass "content type: ${ctype#*: }" || fail "content type: '${ctype}'"
FEED_PROJECT="$chk_project" bash "$E2E_DIR/scripts/feed.sh" set broken >/dev/null
FEED_PROJECT="$chk_project" bash "$E2E_DIR/scripts/feed.sh" show | node -e 'const l=JSON.parse(require("fs").readFileSync(0,"utf8")); if(l[0].tag_name!=="v2026.12.13.0.89-nightly") process.exit(1)' \
  && pass "scenario switch to 'broken' is served" || fail "scenario switch"

echo "5. backup sidecar"
# A real database and the sidecar of the shipped file, in the check project; the backup folder is a host folder inside $tmp. The files
# belong to this user, so that the cleanup can remove them.
bk_uid="$(id -u)"; bk_gid="$(id -g)"
if [ "$bk_uid" = "0" ]; then bk_uid=1000; bk_gid=1000; fi
cat > "$tmp/project/.env" <<ENVFILE
POSTGRES_PASSWORD=${POSTGRES_PASSWORD}
PUID=${bk_uid}
PGID=${bk_gid}
KLARIX_BACKUP_INTERVAL_HOURS=1
KLARIX_BACKUP_KEEP_RECENT=2
ENVFILE
chk up -d --no-deps postgres >/dev/null 2>&1 && pass "database started" || fail "database did not start"
pid=""
for _ in $(seq 1 90); do
  pid="$(chk ps -q postgres | head -1)"
  [ -n "$pid" ] && [ "$(docker inspect -f '{{.State.Health.Status}}' "$pid")" = "healthy" ] && break
  sleep 1
done
chk up -d --no-deps postgres-backup >/dev/null 2>&1 && pass "sidecar started" || fail "sidecar did not start"
bkid="$(chk ps -q postgres-backup | head -1)"
backups="$tmp/project/backups/auto"
for _ in $(seq 1 60); do ls "$backups/recent"/klarix-*.dump >/dev/null 2>&1 && break; sleep 1; done
first="$(ls "$backups/recent"/klarix-*.dump 2>/dev/null | head -1 || true)"
[ -n "$first" ] && pass "first dump right after the database answered: $(basename "$first")" || fail "no dump after the start"
[ -n "$first" ] && [ -f "$backups/daily/klarix-$(date +%Y%m%d).dump" ] && pass "daily copy written" || fail "no daily copy"
[ -n "$first" ] && docker exec -i "$pid" pg_restore --list < "$first" >/dev/null 2>&1 && pass "the dump is readable (pg_restore --list)" || fail "the dump is not readable"
if [ -n "$bkid" ]; then
  # PID 1 is the sidecar's script after the privilege drop: it runs as the configured user and without new privileges
  uid_line="$(docker exec "$bkid" grep '^Uid:' /proc/1/status | tr -s '[:space:]' ' ')"
  nnp_line="$(docker exec "$bkid" grep '^NoNewPrivs:' /proc/1/status | tr -d '[:space:]')"
  case "$uid_line" in "Uid: ${bk_uid} ${bk_uid} ${bk_uid} ${bk_uid} ") pass "privileges dropped: the script runs as ${bk_uid}, not as root" ;; *) fail "sidecar runs as: ${uid_line}" ;; esac
  [ "$nnp_line" = "NoNewPrivs:1" ] && pass "no-new-privileges is active" || fail "no-new-privileges: ${nnp_line}"
  if docker exec "$bkid" sh -c 'touch /probe' >/dev/null 2>&1; then fail "the root file system of the sidecar is writable"; else pass "root file system is read-only"; fi
  # nothing changed: the signal asks for a dump, the change check keeps the file count
  chk kill -s USR1 postgres-backup >/dev/null 2>&1; sleep 4
  chk logs postgres-backup 2>&1 | grep -q "Keine Änderung seit der letzten Sicherung - übersprungen." && pass "unchanged data: no new dump" || fail "no 'unchanged' line in the log"
  [ "$(ls "$backups/recent"/klarix-*.dump | wc -l | tr -d ' ')" = "1" ] && pass "still exactly one dump" || fail "an unchanged database produced another dump"
  # three changes in a row: three signals; retention (KLARIX_BACKUP_KEEP_RECENT=2) keeps the newest two
  chk exec -T postgres psql -U klarix -d klarix -qc "create table e2e_backup_probe (n int); insert into e2e_backup_probe select generate_series(1,250);" >/dev/null 2>&1 || fail "could not create the probe table"
  for i in 1 2 3; do
    chk exec -T postgres psql -U klarix -d klarix -qc "insert into e2e_backup_probe values (${i})" >/dev/null 2>&1
    chk kill -s USR1 postgres-backup >/dev/null 2>&1; sleep 3
  done
  [ "$(ls "$backups/recent"/klarix-*.dump | wc -l | tr -d ' ')" = "2" ] && pass "retention keeps the newest two" || fail "retention: $(ls "$backups/recent" | tr '\n' ' ')"
  [ -z "$(ls -A "$backups/recent" | grep '^\.tmp' || true)" ] && pass "no temporary files left behind" || fail "temporary files left in recent/"
  newest="$(ls -1t "$backups/recent"/klarix-*.dump | head -1)"
  owner="$(docker exec -u "${bk_uid}:${bk_gid}" "$bkid" stat -c '%u:%g' "/backups/auto/recent/$(basename "$newest")")"
  [ "$owner" = "${bk_uid}:${bk_gid}" ] && pass "dump files are owned by ${owner}" || fail "dump file owner ${owner}"
  # The restore of the comment in compose.yaml, command for command: drop, create, pg_restore from the newest dump; the rows are back.
  rows_before="$(chk exec -T postgres psql -U klarix -d klarix -tAc "select count(*) from e2e_backup_probe" 2>/dev/null | tr -d '[:space:]')"
  if [ "$rows_before" = "253" ]; then
    chk exec -T postgres psql -U klarix -d klarix -qc "delete from e2e_backup_probe" >/dev/null 2>&1
    { chk exec -T postgres dropdb -U klarix --force klarix \
      && chk exec -T postgres createdb -U klarix klarix \
      && chk exec -T postgres pg_restore -U klarix -d klarix --no-owner --exit-on-error < "$newest"; } >/dev/null 2>&1 && pass "documented restore commands ran" || fail "documented restore commands failed"
    rows_after="$(chk exec -T postgres psql -U klarix -d klarix -tAc "select count(*) from e2e_backup_probe" 2>/dev/null | tr -d '[:space:]')"
    [ "$rows_after" = "$rows_before" ] && pass "restore: ${rows_after} rows are back (before: ${rows_before})" || fail "restore: ${rows_after} rows, expected ${rows_before}"
  else
    fail "restore not tested: ${rows_before:-no} rows in the probe table instead of 253"
  fi
  # a successful attempt makes the sidecar healthy
  state=""
  for _ in $(seq 1 60); do
    state="$(docker inspect -f '{{.State.Health.Status}}' "$bkid" 2>/dev/null || true)"
    [ "$state" = "healthy" ] && break
    sleep 2
  done
  [ "$state" = "healthy" ] && pass "sidecar health check is healthy" || fail "sidecar health: ${state}"
fi
# PUID 0 is refused (a one-off container, nothing is dumped)
refused="$(chk run --rm --no-deps -e PUID=0 postgres-backup 2>&1 || true)"
grep -q "PUID muss eine Zahl ungleich 0 sein" <<<"$refused" && pass "PUID=0 is refused" || fail "PUID=0 was not refused: ${refused}"
# stopping is prompt: PID 1 handles SIGTERM instead of waiting for the kill timeout
stop_start="$(date +%s)"
chk stop postgres-backup >/dev/null 2>&1
[ "$(( $(date +%s) - stop_start ))" -le 5 ] && pass "stops within 5 seconds" || fail "the sidecar needed more than 5 seconds to stop"

if [ "$failed" = "0" ]; then echo "All checks passed."; else echo "Some checks FAILED." >&2; exit 1; fi
