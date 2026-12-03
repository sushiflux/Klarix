#!/usr/bin/env bash
# Tests entrypoint.sh of the updater image with the hardened flags of the compose file, independent of the updater program: a stub
# replaces /app/klarix-updater in a throwaway layer on top of the image and reports who it runs as.
#
#   entrypoint-test.sh <updater-image>
#
# Cases: PUID/PGID 0 and non-numbers are refused; a first start hands /update, /state and /backups to PUID:PGID and drops to that user
# with the socket's group and no new privileges; a restart on the 700 folders works; a PUID/PGID that differs from the owner of /update
# (the app's user) is refused with the reason and /update is never taken over, while /state and /backups follow a changed PUID/PGID;
# no socket = warning, still starts; the health probe runs as the app user; --user starts directly; unwritable folders are named; the
# database helper (db inspect) runs read-only as the app user and the native SQLite library is in the image.
# Uses only volumes and containers named klarix-upd-e2e-ep-*; the Docker socket is mounted read-only into nothing but the test container.
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker

image="${1:-}"
[ -n "$image" ] || die "usage: entrypoint-test.sh <updater-image>"
docker image inspect "$image" >/dev/null 2>&1 || die "image '$image' not found locally."

test_image="klarix-upd-e2e-ep-test:local"
vols=(klarix-upd-e2e-ep-update klarix-upd-e2e-ep-state klarix-upd-e2e-ep-backups klarix-upd-e2e-ep-data)
failed=0

cleanup() {
  docker rm -f klarix-upd-e2e-ep >/dev/null 2>&1 || true
  docker volume rm "${vols[@]}" >/dev/null 2>&1 || true
  docker image rm "$test_image" >/dev/null 2>&1 || true
}
trap cleanup EXIT

pass() { echo "  ok: $*"; }
fail() { echo "  FAILED: $*" >&2; failed=1; }
expect() { # description output pattern
  if grep -Eq -- "$3" <<<"$2"; then pass "$1"; else fail "$1 (wanted /$3/, got:"; echo "$2" | sed 's/^/      /' >&2; echo "    )" >&2; fi
}

# The stub: reports user, groups, privilege state and the owner and mode of the three folders, then writes into each of them.
docker build -q -t "$test_image" - >/dev/null <<EOF
FROM ${image}
RUN printf '%s\n' '#!/bin/sh' \
  'echo "stub args=\$*"' \
  'echo "uid=\$(id -u) gid=\$(id -g) groups=\$(id -G)"' \
  'grep -E "^NoNewPrivs" /proc/self/status' \
  'for d in /update /state /backups; do echo "dir \$d \$(stat -c "%u:%g %a" \$d)"; done' \
  'touch /update/stub.txt /state/stub.txt /backups/stub.txt && echo writable' \
  > /app/klarix-updater && chmod 755 /app/klarix-updater
EOF

docker volume rm "${vols[@]}" >/dev/null 2>&1 || true
for v in "${vols[@]}"; do docker volume create "$v" >/dev/null; done

sock_gid="$(docker run --rm -v /var/run/docker.sock:/var/run/docker.sock --entrypoint stat "$test_image" -c %g /var/run/docker.sock)"
echo "Docker socket group inside a container on this host: ${sock_gid}"

run() { # docker run arguments... ; the entrypoint arguments follow "$test_image"
  docker run --rm --name klarix-upd-e2e-ep \
    -v "${vols[0]}:/update" -v "${vols[1]}:/state" -v "${vols[2]}:/backups" \
    --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID --read-only --tmpfs /tmp \
    "$@" 2>&1 || true
}
sock=(-v /var/run/docker.sock:/var/run/docker.sock)

echo "refusals"
out="$(run -e PUID=0 -e PGID=1000 "${sock[@]}" "$test_image")"
expect "PUID=0 is refused" "$out" 'FEHLER: PUID=0 .* nicht erlaubt'
out="$(run -e PUID=1000 -e PGID=0 "${sock[@]}" "$test_image")"
expect "PGID=0 is refused" "$out" 'FEHLER: PGID=0 .* nicht erlaubt'
out="$(run -e PUID=abc "${sock[@]}" "$test_image")"
expect "a non-number is refused" "$out" "FEHLER: PUID muss eine Zahl sein"

echo "first start as 1000:1000 with the socket"
out="$(run -e PUID=1000 -e PGID=1000 "${sock[@]}" "$test_image" run)"
expect "the program runs as 1000:1000" "$out" 'uid=1000 gid=1000'
expect "the socket's group is the only supplementary group besides the primary" "$out" "groups=(1000 ${sock_gid}|${sock_gid} 1000)\$|groups=1000 ${sock_gid}"
expect "no new privileges" "$out" 'NoNewPrivs:[[:space:]]+1'
expect "/update is private and owned by 1000:1000" "$out" 'dir /update 1000:1000 700'
expect "/state is private and owned by 1000:1000" "$out" 'dir /state 1000:1000 700'
expect "/backups is owned by 1000:1000" "$out" 'dir /backups 1000:1000 '
expect "the folders are writable" "$out" 'writable'
expect "the arguments reach the program" "$out" 'stub args=run'
if [ "$sock_gid" = "0" ]; then expect "a root-group socket is announced" "$out" 'WARNUNG: Der Docker-Socket gehoert der Gruppe root'; fi

echo "restart on the 700 folders (root can no longer enter them)"
out="$(run -e PUID=1000 -e PGID=1000 "${sock[@]}" "$test_image" run)"
expect "the second start works" "$out" 'uid=1000 gid=1000'
expect "the stub's files from the first run are still there and writable" "$out" 'writable'

echo "a symbolic link in /update is never followed when the modes are tightened"
# A link to a file outside the two private folders; chmod would follow it and change the target's mode.
docker run --rm --user 1000:1000 -v "${vols[0]}:/update" -v "${vols[2]}:/backups" --entrypoint sh "$test_image" \
  -c 'touch /backups/linktarget.txt && chmod 644 /backups/linktarget.txt && ln -s /backups/linktarget.txt /update/link-to-backups' >/dev/null
out="$(run -e PUID=1000 -e PGID=1000 "${sock[@]}" "$test_image" run)"
expect "the start with a link in /update works" "$out" 'uid=1000 gid=1000'
mode="$(docker run --rm -v "${vols[2]}:/backups:ro" --entrypoint stat "$test_image" -c %a /backups/linktarget.txt 2>&1 || true)"
expect "the target of the link keeps its mode (644)" "$mode" '^644$'

echo "PUID/PGID of the updater differ from the app's (the folder /update already belongs to 1000:1000)"
out="$(run -e PUID=2000 -e PGID=2000 "${sock[@]}" "$test_image" run)"
expect "it refuses to start and names the owner and its own user" "$out" "FEHLER: Der Ordner '/update' gehört 1000:1000, der Updater läuft aber als 2000:2000"
expect "the message names the fix: the same PUID and PGID for both services" "$out" 'PUID und PGID von klarix und updater müssen gleich sein'
if grep -q 'uid=2000' <<<"$out"; then fail "the program must not start with a foreign /update"; else pass "the program did not start"; fi
owners="$(docker run --rm -v "${vols[0]}:/update:ro" -v "${vols[1]}:/state:ro" --entrypoint sh "$test_image" -c 'stat -c "%u:%g" /update /update/stub.txt /state /state/stub.txt' 2>&1 || true)"
expect "/update and its content were left alone (never taken over from the app)" "$(head -2 <<<"$owners" | tr '\n' ' ')" '^1000:1000 1000:1000 $'
expect "nothing else was handed over before the refusal" "$(tail -2 <<<"$owners" | tr '\n' ' ')" '^1000:1000 1000:1000 $'

echo "PUID/PGID changed to 2000:2000 for both services (the folder is handed over once, as the message says)"
docker run --rm -v "${vols[0]}:/update" --entrypoint chown "$test_image" -R 2000:2000 /update >/dev/null
out="$(run -e PUID=2000 -e PGID=2000 "${sock[@]}" "$test_image" run)"
expect "the program runs as 2000:2000" "$out" 'uid=2000 gid=2000'
expect "/update stays with 2000:2000" "$out" 'dir /update 2000:2000 700'
owners="$(docker run --rm -v "${vols[0]}:/update:ro" -v "${vols[1]}:/state:ro" --entrypoint sh "$test_image" -c 'stat -c "%u:%g" /update/stub.txt /state/stub.txt' 2>&1 || true)"
expect "the updater's own folders were handed over with their content" "$owners" '^2000:2000$'

echo "health probe"
out="$(run -e PUID=2000 -e PGID=2000 "${sock[@]}" "$test_image" healthcheck)"
expect "the probe runs as the app user, not root" "$out" 'uid=2000 gid=2000'
expect "the probe does not announce a start" "$out" '^stub args=healthcheck'

echo "no Docker socket"
out="$(run -e PUID=2000 -e PGID=2000 "$test_image" run)"
expect "a missing socket is a warning, not a restart loop" "$out" 'WARNUNG: Unter .*docker.sock.* ist kein Docker-Socket'
expect "the program still starts" "$out" 'uid=2000 gid=2000'
expect "without a socket there is no supplementary group" "$out" 'groups=2000$'

echo "started with --user (stage 2 directly)"
out="$(run --user 2000:2000 "${sock[@]}" "$test_image" run)"
expect "the program runs as 2000:2000 without a root stage" "$out" 'uid=2000 gid=2000'
out="$(run --user 3000:3000 "$test_image" run)"
expect "a /update of another user is refused with the reason" "$out" "FEHLER: Der Ordner '/update' gehört 2000:2000, der Updater läuft aber als 3000:3000"
docker run --rm -v "${vols[0]}:/update" --entrypoint chown "$test_image" -R 3000:3000 /update >/dev/null
out="$(run --user 3000:3000 "$test_image" run)"
expect "an unwritable folder is named" "$out" "FEHLER: Der Ordner '/state' fehlt oder ist fuer Benutzer 3000:3000 nicht beschreibbar"

echo "the database helper (db inspect) as the app user, read-only, without network"
# The updater starts this program in a throwaway container to look at klarix.db; here it looks at an empty data folder. The flags are
# the ones of that helper (read-only root file system, no capabilities, no network, the app's user), so a missing native library or a
# write to the root file system shows up here and not in the first real update.
docker run --rm -v "${vols[3]}:/data" --entrypoint chown "$test_image" -R 3000:3000 /data >/dev/null
out="$(docker run --rm --pull never --network none --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges:true --user 3000:3000 \
  -v "${vols[3]}:/data" -v "${vols[2]}:/backups" --entrypoint /app/klarix-updater "$image" db inspect 2>&1 || true)"
expect "db inspect answers one JSON line about the empty data folder" "$out" '^\{"databaseExists":false,'

echo "licence texts and notices of the bundled software"
img() { docker run --rm --entrypoint sh "$@"; }
out="$(img --user 3000:3000 "$image" -c 'cd /app/licenses && for f in README.txt VERSIONS.txt docker-cli-LICENSE.txt docker-cli-NOTICE.txt docker-compose-LICENSE.txt docker-compose-NOTICE.txt go-modules-docker-cli.txt go-modules-docker-compose.txt microsoft-data-sqlite-LICENSE.txt sqlitepclraw-LICENSE.txt sqlite-LICENSE.txt musl-COPYRIGHT.txt spdx/GPL-2.0-only.txt spdx/GPL-3.0-or-later.txt spdx/GCC-exception-3.1.txt spdx/MPL-2.0.txt dotnet-runtime/LICENSE.TXT dotnet-runtime/THIRD-PARTY-NOTICES.TXT; do [ -s "$f" ] && [ -r "$f" ] && echo "readable $f" || echo "MISSING $f"; done' 2>&1 || true)"
expect "every licence file is in /app/licenses and readable by any user" "$out" '^readable dotnet-runtime/THIRD-PARTY-NOTICES.TXT$'
if grep -q '^MISSING' <<<"$out"; then fail "missing licence files: $(grep '^MISSING' <<<"$out" | tr '\n' ' ')"; else pass "no licence file is missing"; fi
out="$(img "$image" -c 'cat /app/licenses/VERSIONS.txt; echo "--- docker"; docker --version; echo "--- compose"; docker compose version; echo "--- alpine"; cat /etc/alpine-release' 2>&1 || true)"
want_docker="$(awk '$1=="docker"{print $2}' <<<"$out")"; want_compose="$(awk '$1=="docker-compose"{print $2}' <<<"$out")"
want_alpine="$(awk '$1=="alpine"{print $2}' <<<"$out")"
expect "docker CLI is the version the licence texts were collected for (${want_docker})" "$out" "Docker version ${want_docker}[, ]"
expect "the Compose plugin is the version of its licence texts (${want_compose})" "$out" "Docker Compose version ${want_compose}\$"
# The SQLite entries cannot be read from a binary: the version list must name them (the licence texts belong to these versions).
expect "the SQLite components are named in the version list" "$(awk '$1 ~ /^(microsoft-data-sqlite|sqlitepclraw|sqlite)$/ {print $1}' <<<"$out" | tr '\n' ' ')" '^microsoft-data-sqlite sqlitepclraw sqlite $'
out2="$(img "$image" -c 'test -r /app/libe_sqlite3.so && echo "native sqlite readable" || echo "native sqlite MISSING"' 2>&1 || true)"
expect "the native SQLite library sits next to the program and is readable" "$out2" '^native sqlite readable$'
expect "Alpine is the release of the package licence list (${want_alpine})" "$out" "^${want_alpine}\\.[0-9]+\$"
# A package that was added to the image but is not in the notices would ship without its licence line.
out="$(img "$image" -c 'for p in $(apk info); do grep -q "^| $p |" /app/THIRD-PARTY-NOTICES.md && echo "listed $p" || echo "UNLISTED $p"; done; grep -c "^## Updater image" /app/THIRD-PARTY-NOTICES.md' 2>&1 || true)"
if grep -q '^UNLISTED' <<<"$out"; then fail "installed Alpine packages missing in THIRD-PARTY-NOTICES.md (scripts/notices/updater-image.json): $(grep '^UNLISTED' <<<"$out" | sed 's/UNLISTED //' | tr '\n' ' ')"; else pass "every installed Alpine package is listed in THIRD-PARTY-NOTICES.md"; fi
expect "THIRD-PARTY-NOTICES.md has the updater image section" "$out" '^1$'

if [ "$failed" = "0" ]; then echo "All entrypoint checks passed."; else echo "Some entrypoint checks FAILED." >&2; exit 1; fi
