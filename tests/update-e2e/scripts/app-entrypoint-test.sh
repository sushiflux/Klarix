#!/usr/bin/env bash
# Tests the folder hand-over of the APP's entrypoint.sh (repository root) with the hardened flags of the compose file, independent of the
# application: a stub replaces "dotnet" in a throwaway image built from the real runtime base image and reports who it runs as and who
# owns /data and /update. Optionally also tests the updater's entrypoint together with it (second argument).
#
#   app-entrypoint-test.sh [<updater-image>]
#
# Cases: a fresh /data and /update (owned by root) go to PUID:PGID; a restart on the 700 folders works; without /update (Unraid, plain
# Docker) nothing is created and nothing is reported; a changed PUID/PGID hands /data AND /update over, content included, and never follows
# a link out of the folder; when /update cannot be handed over the app still starts and says so; with the updater image: both services with
# new equal IDs start without a manual step (the updater first waits, the app takes /update over, the updater then starts), and a real
# mismatch (different IDs) is refused by the updater while the app keeps the folder. The data lives in the SQLite file klarix.db, so the app
# starts without any DB_* value; it is told that the secrets file was created only in the start that really created it (a value from
# outside is dropped, an existing or old secrets file never sets it); an unusable DB_PROVIDER is refused before a secrets file is written.
# Uses only volumes and containers named klarix-upd-e2e-ap-*.
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker

updater_image="${1:-}"
app_test_image="klarix-upd-e2e-ap-app:local"
upd_test_image="klarix-upd-e2e-ap-upd:local"
base_image="mcr.microsoft.com/dotnet/aspnet:11.0"
vols=(klarix-upd-e2e-ap-data klarix-upd-e2e-ap-update klarix-upd-e2e-ap-other klarix-upd-e2e-ap-data2 klarix-upd-e2e-ap-update2 klarix-upd-e2e-ap-state klarix-upd-e2e-ap-backups klarix-upd-e2e-ap-refused klarix-upd-e2e-ap-legacy)
failed=0
ctx="$(mktemp -d)"

cleanup() {
  docker rm -f klarix-upd-e2e-ap >/dev/null 2>&1 || true
  docker volume rm "${vols[@]}" >/dev/null 2>&1 || true
  docker image rm "$app_test_image" "$upd_test_image" >/dev/null 2>&1 || true
  rm -rf "$ctx"
}
trap cleanup EXIT

pass() { echo "  ok: $*"; }
fail() { echo "  FAILED: $*" >&2; failed=1; }
expect() { # description output pattern
  if grep -Eq -- "$3" <<<"$2"; then pass "$1"; else fail "$1 (wanted /$3/, got:"; echo "$2" | sed 's/^/      /' >&2; echo "    )" >&2; fi
}
refute() { # description output pattern
  if grep -Eq -- "$3" <<<"$2"; then fail "$1 (found /$3/ in:"; echo "$2" | sed 's/^/      /' >&2; echo "    )" >&2; else pass "$1"; fi
}

# The app image: the real entrypoint on the real runtime base, a stub instead of the application.
cp "$ROOT/entrypoint.sh" "$ctx/entrypoint.sh"
cat > "$ctx/dotnet" <<'EOF'
#!/bin/sh
echo "stub args=$*"
echo "uid=$(id -u) gid=$(id -g) groups=$(id -G)"
echo "secrets_created=${KLARIX_SECRETS_CREATED:-unset} db_host=${DB_HOST:-unset}"
grep -E "^NoNewPrivs" /proc/self/status
for d in /data /update; do if [ -d "$d" ]; then echo "dir $d $(stat -c "%u:%g %a" "$d")"; else echo "nodir $d"; fi; done
touch /data/stub.txt && echo "data writable"
if [ -d /update ]; then touch /update/stub.txt && echo "update writable"; fi
EOF
cat > "$ctx/Dockerfile" <<EOF
FROM ${base_image}
WORKDIR /app
COPY entrypoint.sh /app/entrypoint.sh
COPY dotnet /usr/local/bin/dotnet
RUN sed -i 's/\r\$//' /app/entrypoint.sh /usr/local/bin/dotnet && chmod 755 /app/entrypoint.sh /usr/local/bin/dotnet
ENTRYPOINT ["./entrypoint.sh"]
EOF
docker build -q -t "$app_test_image" "$(host_path "$ctx")" >/dev/null

docker volume rm "${vols[@]}" >/dev/null 2>&1 || true
for v in "${vols[@]}"; do docker volume create "$v" >/dev/null; done

hardened=(--security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID --read-only --tmpfs /tmp)
appenv=(-e KLARIX_UPDATE_DIR=/update)
run_app() { # data volume, update volume or "-" , extra docker arguments...
  local data="$1" update="$2"; shift 2
  local mounts=(-v "$data:/data")
  if [ "$update" != "-" ]; then mounts+=(-v "$update:/update"); fi
  docker run --rm --name klarix-upd-e2e-ap "${mounts[@]}" "${hardened[@]}" "${appenv[@]}" "$@" "$app_test_image" 2>&1 || true
}
owners() { # volume... prints "uid:gid" of the given paths inside volume mounts, root with all capabilities (a test helper, not the product)
  docker run --rm -v "${vols[0]}:/data:ro" -v "${vols[1]}:/update:ro" -v "${vols[2]}:/other:ro" --entrypoint sh "$app_test_image" -c "stat -c '%u:%g' $*" 2>&1 || true
}

echo "first start as 1000:1000 on fresh volumes"
out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=1000 -e PGID=1000)"
expect "the application runs as 1000:1000" "$out" 'uid=1000 gid=1000'
expect "no new privileges" "$out" 'NoNewPrivs:[[:space:]]+1'
expect "/data is owned by 1000:1000" "$out" 'dir /data 1000:1000 '
expect "/update is owned by 1000:1000" "$out" 'dir /update 1000:1000 '
expect "both folders are writable" "$out" 'data writable'
expect "the application starts without any DB_* setting" "$out" 'db_host=unset'
expect "the first start announces the secrets file it created" "$out" 'secrets_created=1 '
expect "the shared folder is writable" "$out" 'update writable'
refute "nothing is reported" "$out" 'WARNUNG|FEHLER'

echo "restart on the 700 folders (root can no longer enter them)"
out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=1000 -e PGID=1000)"
expect "the second start works" "$out" 'uid=1000 gid=1000'
expect "the second start does not claim to have created the secrets file" "$out" 'secrets_created=unset '
refute "nothing is reported" "$out" 'WARNUNG|FEHLER'
out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=1000 -e PGID=1000 -e KLARIX_SECRETS_CREATED=1)"
expect "a KLARIX_SECRETS_CREATED from outside is dropped" "$out" 'secrets_created=unset '

echo "DB_PROVIDER: sqlite and the old PostgreSQL values pass, anything else is refused before a secrets file is written"
out="$(run_app "${vols[3]}" - -e PUID=1000 -e PGID=1000 -e DB_PROVIDER=SQLite)"
expect "sqlite is accepted" "$out" 'uid=1000 gid=1000'
out="$(run_app "${vols[3]}" - -e PUID=1000 -e PGID=1000 -e DB_PROVIDER=postgresql)"
expect "an old postgresql value is accepted (the application logs that it is ignored)" "$out" 'uid=1000 gid=1000'
out="$(run_app "${vols[7]}" - -e PUID=1000 -e PGID=1000 -e DB_PROVIDER=mssql)"
expect "SQL Server is refused with the line of the backend" "$out" '^\[Klarix\] Start abgebrochen: SQL Server wird nicht mehr unterstützt \(DB_PROVIDER=mssql\)\. Klarix speichert seine Daten in der SQLite-Datei klarix\.db im Datenordner; DB_PROVIDER entfernen\.$'
out="$(run_app "${vols[7]}" - -e PUID=1000 -e PGID=1000 -e DB_PROVIDER=sqlite3)"
expect "an unknown value is refused" "$out" 'Start abgebrochen: DB_PROVIDER=sqlite3 ist kein gültiger Wert\. Klarix speichert seine Daten'
refute "the application did not start" "$out" 'uid=1000 gid=1000'
got="$(docker run --rm -v "${vols[7]}:/data:ro" --entrypoint sh "$app_test_image" -c 'ls -A /data | wc -l' 2>&1 || true)"
expect "a refused start leaves no secrets file behind" "$got" '^0$'

echo "a secrets file of an installation from before the rename is never announced as created"
docker run --rm -v "${vols[8]}:/data" --entrypoint sh "$app_test_image" -c \
  'printf "Jwt__Secret=aaa\nEncryption__Key=bbb=\n" > /data/fluxo_secrets.env' >/dev/null
out="$(run_app "${vols[8]}" - -e PUID=1000 -e PGID=1000)"
expect "the old secrets file is used" "$out" 'Verwende vorhandene fluxo_secrets.env'
expect "its start does not claim to have created a secrets file" "$out" 'secrets_created=unset '

echo "no shared folder (Unraid, plain Docker)"
out="$(run_app "${vols[3]}" - -e PUID=1000 -e PGID=1000)"
expect "the application starts without /update" "$out" 'uid=1000 gid=1000'
expect "no /update folder is created" "$out" 'nodir /update'
refute "nothing is reported" "$out" 'WARNUNG|FEHLER'

echo "PUID/PGID changed to 2000:2000 (a file of /update is a link to a file outside of it)"
# Set up as root (a test helper): the target file belongs to 1000, like the content of /update, and /update is a 700 folder of 1000.
docker run --rm -v "${vols[2]}:/other" -v "${vols[1]}:/update" --entrypoint sh "$app_test_image" \
  -c 'echo keep > /other/target.txt && chmod 644 /other/target.txt && chown 1000:1000 /other/target.txt \
     && ln -s /other/target.txt /update/link-to-other && mkdir -p /update/runs && echo x > /update/runs/old.log \
     && chown -R -h 1000:1000 /update && chmod 700 /update' >/dev/null
out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=2000 -e PGID=2000)"
expect "the application runs as 2000:2000" "$out" 'uid=2000 gid=2000'
expect "/data was handed over" "$out" 'dir /data 2000:2000 '
expect "/update was handed over" "$out" 'dir /update 2000:2000 '
expect "the shared folder is writable for the new user" "$out" 'update writable'
refute "nothing is reported" "$out" 'WARNUNG|FEHLER'
got="$(owners /update/runs/old.log /update/stub.txt /other/target.txt)"
expect "the content of /update was handed over" "$(head -2 <<<"$got" | tr '\n' ' ')" '^2000:2000 2000:2000 $'
expect "the target of the link outside the folder was not touched" "$(tail -1 <<<"$got")" '^1000:1000$'

echo "/update cannot be handed over: the application still starts and says so"
# /data already belongs to the new user (nothing to hand over there); /update belongs to 3000 and the container has no CHOWN right.
docker run --rm -v "${vols[4]}:/update" --entrypoint chown "$app_test_image" 3000:3000 /update >/dev/null
docker run --rm -v "${vols[3]}:/data" --entrypoint chown "$app_test_image" -R 4000:4000 /data >/dev/null
out="$(docker run --rm --name klarix-upd-e2e-ap -v "${vols[3]}:/data" -v "${vols[4]}:/update" --security-opt no-new-privileges:true --cap-drop ALL \
  --cap-add SETUID --cap-add SETGID --read-only --tmpfs /tmp "${appenv[@]}" -e PUID=4000 -e PGID=4000 "$app_test_image" 2>&1 || true)"
expect "the application starts" "$out" 'uid=4000 gid=4000'
expect "the problem with /update is reported, not fatal" "$out" "WARNUNG: Der Austauschordner '/update' kann nicht an 4000:4000 uebergeben werden"

if [ -n "$updater_image" ]; then
  docker image inspect "$updater_image" >/dev/null 2>&1 || { echo "image '$updater_image' not found locally." >&2; exit 2; }
  # The updater with a stub program, like in entrypoint-test.sh (it needs /state and /backups of its own).
  docker build -q -t "$upd_test_image" - >/dev/null <<EOF
FROM ${updater_image}
RUN printf '%s\n' '#!/bin/sh' \
  'echo "updater stub uid=\$(id -u) gid=\$(id -g)"' \
  'echo "dir /update \$(stat -c "%u:%g" /update)"' \
  'touch /update/updater-stub.txt && echo "update writable"' \
  > /app/klarix-updater && chmod 755 /app/klarix-updater
EOF
  run_upd() { # PUID PGID
    docker run --rm --name klarix-upd-e2e-ap -v "${vols[1]}:/update" -v "${vols[5]}:/state" -v "${vols[6]}:/backups" \
      --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID --cap-add KILL --read-only --tmpfs /tmp \
      -e PUID="$1" -e PGID="$2" "$upd_test_image" run 2>&1 || true
  }

  echo "app and updater, both 1000:1000 (the shared folder of the case above is handed back first)"
  run_app "${vols[0]}" "${vols[1]}" -e PUID=1000 -e PGID=1000 >/dev/null
  out="$(run_upd 1000 1000)"
  expect "the updater starts and writes into the folder" "$out" 'update writable'
  expect "the folder still belongs to 1000:1000" "$out" 'dir /update 1000:1000'

  echo "both services get new equal IDs 3000:3000, no manual step"
  out="$(run_upd 3000 3000)"
  expect "the updater alone is refused (the app has not taken the folder yet)" "$out" "FEHLER: Der Ordner '/update' gehört 1000:1000, der Updater läuft aber als 3000:3000"
  expect "the refusal names the normal way (the app hands it over at its next start)" "$out" 'übergibt die App den Ordner beim nächsten Start selbst'
  out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=3000 -e PGID=3000)"
  expect "the app takes /update over" "$out" 'dir /update 3000:3000 '
  out="$(run_upd 3000 3000)"
  expect "the updater now starts" "$out" 'updater stub uid=3000 gid=3000'
  expect "and writes into the folder" "$out" 'update writable'
  expect "the folder belongs to 3000:3000" "$out" 'dir /update 3000:3000'
  out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=3000 -e PGID=3000)"
  expect "the app still reads what the updater wrote" "$out" 'update writable'

  echo "a real mismatch: the updater runs as 3001:3001, the app keeps 3000:3000"
  out="$(run_upd 3001 3001)"
  expect "the updater refuses and names both users" "$out" "gehört 3000:3000, der Updater läuft aber als 3001:3001"
  out="$(run_app "${vols[0]}" "${vols[1]}" -e PUID=3000 -e PGID=3000)"
  expect "the app keeps the folder" "$out" 'dir /update 3000:3000 '
else
  echo "(no updater image given: the combined app and updater cases are skipped)"
fi

if [ "$failed" = "0" ]; then echo "All app entrypoint checks passed."; else echo "Some app entrypoint checks FAILED." >&2; exit 1; fi
