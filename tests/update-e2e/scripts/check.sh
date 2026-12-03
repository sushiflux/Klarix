#!/usr/bin/env bash
# Checks the parts of the harness that need neither the app images nor the updater program:
#   1. shell syntax of every script, unit tests of the feed generator
#   2. the shipped compose file and the test override (Compose config, hardening of every service, the socket only in the updater,
#      no database service, no port except the app's)
#   3. the local registry: start, push, pull by "localhost" and by "127.0.0.1", stop
#   4. the fake feed: start, serve a scenario, replace it atomically, content type
# The database is the app's SQLite file in the data volume: its backup, restore and move from PostgreSQL are tested with the app image
# (scripts/drive.ts, the scenarios of the README), not here.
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
# The shipped file needs no password and no variable at all: SQLite is the one database, there is no database service.
if docker compose -f "$(host_path "$shipped")" config >/dev/null 2>&1; then pass "the shipped file needs no variable to start"; else fail "the shipped file does not resolve without variables"; fi
default_services="$(docker compose -f "$(host_path "$shipped")" config --services | sort | tr '\n' ' ')"
[ "$default_services" = "klarix " ] && pass "default profile: $default_services" || fail "default profile services: $default_services"
profile_services="$(docker compose -f "$(host_path "$shipped")" --profile updater config --services | sort | tr '\n' ' ')"
[ "$profile_services" = "klarix updater " ] && pass "profile updater: $profile_services" || fail "profile updater services: $profile_services"
if grep -vE '^[[:space:]]*#' "$shipped" | grep -qiE 'postgres'; then fail "the shipped compose file has a PostgreSQL service or setting (only its comments may mention the old database)"; else pass "the shipped file has no PostgreSQL service or setting"; fi

merged="$(docker compose -f "$(host_path "$shipped")" -f "$(host_path "$override")" --profile updater config --format json)"
echo "$merged" | node -e '
const cfg = JSON.parse(require("fs").readFileSync(0, "utf8"));
const s = cfg.services; const problems = [];
const sock = (svc) => (svc.volumes || []).some((v) => (v.target || "") === "/var/run/docker.sock");
for (const name of ["klarix", "updater", "feed"]) {
  const svc = s[name];
  if (!svc) { problems.push(name + " missing"); continue; }
  if (svc.read_only !== true) problems.push(name + ": root file system is not read-only");
  if (!(svc.security_opt || []).includes("no-new-privileges:true")) problems.push(name + ": no-new-privileges missing");
  if (!(svc.cap_drop || []).includes("ALL")) problems.push(name + ": cap_drop ALL missing");
  if (name !== "klarix" && svc.ports) problems.push(name + ": publishes a port");
  if (name !== "updater" && sock(svc)) problems.push(name + ": mounts the Docker socket");
}
if (!sock(s.updater)) problems.push("updater: no Docker socket");
if (s.postgres || s["postgres-backup"]) problems.push("the shipped file has a database service");
// The updater reaches the backups through one host folder; the app writes its own backups into the data volume (folder backups).
const ub = (s.updater.volumes || []).filter((v) => v.target === "/backups");
if (ub.length !== 1 || ub[0].type !== "bind") problems.push("the updater must mount one host folder at /backups: " + JSON.stringify(ub.map((v) => v.type)));
for (const v of (s.klarix.volumes || [])) if (v.target === "/backups") problems.push("the app mounts the backup folder of the updater");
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
' && pass "merged config: hardening, socket only in the updater, no extra ports, named volumes only for the app, the updater reaches the backups through one host folder" || fail "merged config (see above)"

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

if [ "$failed" = "0" ]; then echo "All checks passed."; else echo "Some checks FAILED." >&2; exit 1; fi
