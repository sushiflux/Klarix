#!/bin/sh
# Container entrypoint of the updater, in two stages like the app's entrypoint.sh.
#   Stage 1 (root): the container starts as root only to hand /state and /backups to the configured user, to prepare /update and to read
#   the group of the Docker socket. PUID/PGID default to the same values as the app's image (99:100); the compose file passes the same
#   pair to both containers, because both read and write /update. PUID 0 and PGID 0 are refused. Then it runs this script again as that
#   user (setpriv: the socket's group as the only supplementary group, no new privileges). Root needs only CHOWN, SETUID and SETGID.
#   Stage 2 (app user): checks the folders, starts the program. A container started with --user begins here directly.
#
# /update belongs to the app's user, not to the updater: it is shared with the app, which must always be able to read what is in it.
# The updater therefore only hands over a fresh folder (owned by root, as Docker creates a new volume) and never takes over a folder that
# already belongs to another user. With a different PUID/PGID than the app it does not start and says why. The app's own entrypoint
# hands the folder to its PUID/PGID at every start, so after a changed PUID/PGID for both services the app takes it over and the updater
# (restarted by Docker) finds it right.
#
# umask 077: everything the updater writes is readable by its user only (files 600, folders 700).
set -eu
umask 077

program=/app/klarix-updater
update_dir=/update
state_dir=/state
backup_dir=/backups
socket=/var/run/docker.sock

die() { echo "[Klarix-Updater] FEHLER: $*" >&2; exit 1; }
warn() { echo "[Klarix-Updater] WARNUNG: $*" >&2; }

# Validates PUID and PGID (numbers, never 0) into the variables puid and pgid.
read_ids() {
  puid="${PUID:-99}"
  pgid="${PGID:-100}"
  case "$puid" in ''|*[!0-9]*) die "PUID muss eine Zahl sein (ist: '$puid')." ;; esac
  case "$pgid" in ''|*[!0-9]*) die "PGID muss eine Zahl sein (ist: '$pgid')." ;; esac
  [ "$pgid" != "0" ] || die "PGID=0 (root-Gruppe) ist nicht erlaubt: der Updater laeuft nie mit Root-Rechten. Bitte eine normale Gruppen-ID setzen."
  [ "$puid" != "0" ] || die "PUID=0 (root) ist nicht erlaubt: der Updater laeuft nie mit Root-Rechten. Bitte eine normale Benutzer-ID setzen."
}

# Hands one folder (and its content) to puid:pgid. Same approach as the app's entrypoint: with only CHOWN, root can neither list nor
# enter a 700 folder of another owner, so the top folder is looked at first and nothing is touched when it already belongs to the
# configured user; otherwise the content is handed over as the CURRENT owner (CHOWN as its only ambient capability), the top folder last.
own_dir() {
  dir="$1"
  [ -d "$dir" ] || die "Der Ordner '$dir' fehlt (Volume oder Bind-Mount in der Compose-Datei pruefen)."
  old="$(stat -c "%u:%g" "$dir")" || die "Besitzer von '$dir' nicht lesbar."
  [ "$old" != "$puid:$pgid" ] || return 0
  old_uid="${old%%:*}"
  old_gid="${old#*:}"
  handover_ok=0
  if [ "$old_uid" = "0" ]; then
    find "$dir" -depth -mindepth 1 \( ! -user "$puid" -o ! -group "$pgid" \) -exec chown -h "$puid:$pgid" {} + || handover_ok=1
  else
    setpriv --reuid="$old_uid" --regid="$old_gid" --clear-groups --inh-caps=+chown --ambient-caps=+chown -- \
      find "$dir" -depth -mindepth 1 \( ! -user "$puid" -o ! -group "$pgid" \) -exec chown -h "$puid:$pgid" {} + || handover_ok=1
  fi
  chown -h "$puid:$pgid" "$dir" 2>/dev/null || true
  if [ "$(stat -c "%u:%g" "$dir")" != "$puid:$pgid" ] && [ "$old_uid" != "0" ]; then
    setpriv --reuid="$old_uid" --regid="$old_gid" --clear-groups --inh-caps=+chown --ambient-caps=+chown -- chown -h "$puid:$pgid" "$dir" 2>/dev/null || true
  fi
  [ "$(stat -c "%u:%g" "$dir")" = "$puid:$pgid" ] || die "Der Ordner '$dir' kann nicht an $puid:$pgid uebergeben werden (CHOWN-Recht fehlt?). Auf dem Host einmal ausfuehren: chown -R $puid:$pgid <Ordner auf dem Host>"
  if [ "$handover_ok" != "0" ]; then
    warn "Nicht alle Dateien in '$dir' konnten an $puid:$pgid uebergeben werden. Auf dem Host einmal ausfuehren: chown -R $puid:$pgid <Ordner auf dem Host>"
  fi
}

# Prepares the folder shared with the app. Only a folder owned by root (a new volume) is handed to puid:pgid; a folder that belongs to
# another user is left exactly as it is, because taking it over would lock that user out (the app could no longer read the answers and
# the heartbeat).
prepare_shared_dir() {
  dir="$1"
  [ -d "$dir" ] || die "Der Ordner '$dir' fehlt (Volume oder Bind-Mount in der Compose-Datei pruefen)."
  owner="$(stat -c "%u" "$dir")" || die "Besitzer von '$dir' nicht lesbar."
  if [ "$owner" = "0" ]; then
    own_dir "$dir"
  fi
}

# Stops with the reason when the shared folder belongs to a user other than the one the updater runs as (arguments: that uid and gid).
# Nothing is changed: the updater never takes the folder over, so the only fix is the same PUID/PGID for the app and the updater.
require_shared_dir_owner() {
  [ -d "$update_dir" ] || return 0
  shared_owner="$(stat -c "%u:%g" "$update_dir")" || die "Besitzer von '$update_dir' nicht lesbar."
  [ "${shared_owner%%:*}" != "$1" ] || return 0
  die "Der Ordner '$update_dir' gehört $shared_owner, der Updater läuft aber als $1:$2. Der Updater übernimmt den Ordner nie von der App, damit die App ihn weiter lesen kann. PUID und PGID von klarix und updater müssen gleich sein (beide aus der .env, ohne eigene Werte gilt 1000:1000). Hast du PUID und PGID für beide Dienste geändert, übergibt die App den Ordner beim nächsten Start selbst an den neuen Benutzer (docker compose up -d), der Updater startet danach von allein. Unterscheiden sich die Werte beider Dienste, in der .env angleichen. Hilft beides nicht, den Ordner einmal von Hand übergeben (Volume-Name mit 'docker volume ls' prüfen): docker run --rm -v klarix_update:/update alpine chown -R $1:$2 /update"
}

# ---- stage 1: root -> app user -----------------------------------------------------------------------------------------------
if [ "$(id -u)" = "0" ]; then
  read_ids

  # The health probe reads the heartbeat in /update, which root cannot enter (700, owned by the app user): run it as that user.
  if [ "${1:-}" = "healthcheck" ]; then
    exec setpriv --reuid="$puid" --regid="$pgid" --clear-groups --no-new-privs -- "$program" healthcheck
  fi

  prepare_shared_dir "$update_dir"
  require_shared_dir_owner "$puid" "$pgid"
  own_dir "$state_dir"
  own_dir "$backup_dir"

  # The group that may use the Docker socket becomes the only supplementary group of the program. Without a socket the program still
  # starts and reports "Docker nicht erreichbar" in its heartbeat, so the app shows the right reason instead of a restart loop.
  groups_arg="--clear-groups"
  if [ -S "$socket" ]; then
    sock_gid="$(stat -c "%g" "$socket")" || die "Gruppe von '$socket' nicht lesbar."
    groups_arg="--groups=$sock_gid"
    if [ "$sock_gid" = "0" ]; then
      warn "Der Docker-Socket gehoert der Gruppe root (0): der Updater tritt dieser Gruppe bei. Fuer eine engere Rechtevergabe eine eigene Docker-Gruppe fuer den Socket verwenden (Docker Desktop und manche Hosts legen ihn mit Gruppe root an)."
    fi
  else
    warn "Unter '$socket' ist kein Docker-Socket eingehaengt (DOCKER_SOCKET in .env pruefen). Der Updater startet ohne Docker-Zugriff."
  fi

  export HOME=/tmp
  echo "[Klarix-Updater] Starte (Benutzer $puid:$pgid)..."
  exec setpriv --reuid="$puid" --regid="$pgid" "$groups_arg" --no-new-privs -- /app/entrypoint.sh "$@"
fi

# ---- stage 2: app user ---------------------------------------------------------------------------------------------------------

if [ "${1:-}" = "healthcheck" ]; then
  exec "$program" healthcheck
fi

# Also checked here, for a container started with --user (no stage 1), and as the last word before the program starts.
require_shared_dir_owner "$(id -u)" "$(id -g)"

for dir in "$update_dir" "$state_dir" "$backup_dir"; do
  [ -d "$dir" ] && [ -w "$dir" ] || die "Der Ordner '$dir' fehlt oder ist fuer Benutzer $(id -u):$(id -g) nicht beschreibbar (Besitzer/Rechte pruefen, PUID/PGID setzen)."
done

# /update and /state: private to the app user, content from earlier runs tightened once (the backup folder keeps the host's mode).
chmod 700 "$update_dir" "$state_dir" 2>/dev/null || warn "Die Rechte von '$update_dir' und '$state_dir' konnten nicht auf 700 gesetzt werden."
find "$update_dir" "$state_dir" -perm /077 \( -type f -o -type d \) -exec chmod go-rwx {} + || warn "Nicht alle Dateien in '$update_dir' und '$state_dir' konnten auf private Rechte (600/700) gesetzt werden."

exec "$program" "$@"
