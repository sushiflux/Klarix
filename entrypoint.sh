#!/bin/sh
# Container entrypoint in two stages.
#   Stage 1 (root): the container starts as root only to hand the data folder (and the folder shared with the updater, if mounted) to the
#   configured user. PUID/PGID default to Unraid's nobody:users (99:100), the owner Unraid gives a new appdata folder; other hosts set
#   their own. PUID 0 and PGID 0 are refused.
#   Then it runs this script again as that user (setpriv, no new privileges). Root needs only the capabilities CHOWN, SETUID and SETGID.
#   Stage 2 (app user): secrets, permissions, start of the app. A container started with --user begins here directly.
#
# umask 077: the secrets file, the signing keys and everything else the app writes are readable by the app user only (files 600,
# folders 700); data written by earlier versions is tightened once. This happens in stage 2, as the owner, so no extra capability
# (FOWNER, DAC_OVERRIDE) is needed.
#
# Secrets, in this order of precedence: a plain environment variable, a *_FILE variable pointing at a file (Compose secrets, Docker
# secrets), the generated secrets file in the data folder. JWT secret and encryption key are generated at the first start.
#
# Database: Klarix keeps its data in the SQLite file klarix.db inside the data folder, so there is nothing to configure and nothing to
# check here. DB_HOST, DB_PORT, DB_NAME, DB_USER and DB_PASSWORD (or DB_PASSWORD_FILE) are read by the application only to move the data
# of an older, PostgreSQL based version once; they are optional and never required.
set -eu
umask 077

data_dir="${DATA_PATH:-/data}"
# Shared with the updater of a Docker Compose installation (the compose file sets the same variable for the app).
update_dir="${KLARIX_UPDATE_DIR:-/update}"
# Optional folder for the automatic database backups (the Unraid template's "Backups" field maps a folder on the array to it). It exists
# only where it is mapped; the root file system is read-only, so nothing creates it.
backup_dir="/backups"
secrets_file="$data_dir/klarix_secrets.env"
# Installations from before the rename (and every Docker install of v2026.0.38) keep their generated keys in this file. It is read for
# good, never renamed and never replaced by new keys (a new key would make every stored bank credential and TOTP secret unreadable).
legacy_secrets_file="$data_dir/fluxo_secrets.env"

die() { echo "[Klarix] FEHLER: $*" >&2; exit 1; }
# A problem that stops the start when the second argument is 1 and is only reported otherwise.
problem() { if [ "$2" = "1" ]; then die "$1"; fi; echo "[Klarix] WARNUNG: $1" >&2; }

# Hands one folder (and its content) to puid:pgid. Arguments: folder, name for messages, "1" when a failure must stop the start (the data
# folder) or "0" when it is only reported (the folder shared with the updater: updates are optional, the app must start without them).
# Hardened setup (only CHOWN, SETUID, SETGID): once the folder is 700 and owned by the app user, root can neither list nor enter it
# (no DAC_READ_SEARCH/DAC_OVERRIDE), so a recursive find as root would abort the start. The top folder is looked at first (stat needs
# no access to its content) and nothing is touched when it already belongs to the configured user: from then on stage 2 does
# everything as the owner.
# Owner or group differ (first start, or PUID/PGID changed): the content is handed over first, as the CURRENT owner of the top folder
# (setpriv, with CHOWN as the only ambient capability; the owner can enter its own 700 folders), children before parents, and the
# top folder last (see the check below). Root itself owns the content on a fresh volume and can reach it directly.
# find does not follow links and chown -h changes the link itself, so a link in the folder never reaches a file outside of it.
own_dir() {
  dir="$1"
  label="$2"
  fatal="$3"
  old="$(stat -c "%u:%g" "$dir")" || { problem "Besitzer von '$dir' nicht lesbar." "$fatal"; return 0; }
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
  # The top folder last. The result is checked instead of the exit code: the Rust coreutils of the Ubuntu 26.04 base image (.NET 11 images)
  # report success for a chown on a 700 folder of another owner without changing anything (root has no DAC_READ_SEARCH here). If root
  # did not manage, the current owner does it with CAP_CHOWN, like for the content above.
  chown -h "$puid:$pgid" "$dir" 2>/dev/null || true
  if [ "$(stat -c "%u:%g" "$dir")" != "$puid:$pgid" ] && [ "$old_uid" != "0" ]; then
    setpriv --reuid="$old_uid" --regid="$old_gid" --clear-groups --inh-caps=+chown --ambient-caps=+chown -- chown -h "$puid:$pgid" "$dir" 2>/dev/null || true
  fi
  if [ "$(stat -c "%u:%g" "$dir")" != "$puid:$pgid" ]; then
    problem "Der $label '$dir' kann nicht an $puid:$pgid uebergeben werden (CHOWN-Recht fehlt?). Auf dem Host einmal ausfuehren: chown -R $puid:$pgid <$label>" "$fatal"
    return 0
  fi
  # Never silent and never fatal: what stays out of reach is reported, stage 2 checks the folder and says what to do
  if [ "$handover_ok" != "0" ]; then
    echo "[Klarix] WARNUNG: Nicht alle Dateien in '$dir' konnten an $puid:$pgid uebergeben werden. Auf dem Host einmal ausfuehren: chown -R $puid:$pgid <$label>" >&2
  fi
}

# ---- stage 1: root -> app user -----------------------------------------------------------------------------------------------
if [ "$(id -u)" = "0" ]; then
  puid="${PUID:-99}"
  pgid="${PGID:-100}"
  case "$puid" in ''|*[!0-9]*) die "PUID muss eine Zahl sein (ist: '$puid')." ;; esac
  case "$pgid" in ''|*[!0-9]*) die "PGID muss eine Zahl sein (ist: '$pgid')." ;; esac
  [ "$pgid" != "0" ] || die "PGID=0 (root-Gruppe) ist nicht erlaubt: die Anwendung laeuft nie mit Root-Rechten. Bitte eine normale Gruppen-ID setzen (Unraid: 100)."
  [ "$puid" != "0" ] || die "PUID=0 (root) ist nicht erlaubt: die Anwendung laeuft nie mit Root-Rechten. Bitte eine normale Benutzer-ID setzen (Unraid: 99)."

  mkdir -p "$data_dir" || die "Der Datenordner '$data_dir' kann nicht angelegt werden."
  own_dir "$data_dir" Datenordner 1
  # The folder shared with the updater (Docker Compose) belongs to the app: the updater never takes it over, so after a changed PUID/PGID
  # this is where the new user gets it. It exists only where it is mounted (Compose); nothing is created for Unraid or plain Docker.
  if [ -d "$update_dir" ]; then own_dir "$update_dir" Austauschordner 0; fi
  # Same for the optional backup folder: it belongs to the app user, too. Never fatal: without it the backups stay in the data folder.
  if [ -d "$backup_dir" ]; then own_dir "$backup_dir" Sicherungsordner 0; fi

  # The root file system is read-only in the hardened setup; /tmp is a RAM disk
  export HOME=/tmp
  exec setpriv --reuid="$puid" --regid="$pgid" --clear-groups --no-new-privs -- /app/entrypoint.sh "$@"
fi

# ---- stage 2: app user ---------------------------------------------------------------------------------------------------------

# Maps VAR_FILE to VAR when VAR is not set itself. The names are fixed in this script, never taken from user input.
file_secret() {
  target="$1"
  source_var="$2"
  eval "file=\${$source_var:-}"
  [ -n "$file" ] || return 0
  eval "current=\${$target:-}"
  [ -z "$current" ] || return 0
  [ -r "$file" ] || die "$source_var zeigt auf '$file', die Datei ist nicht lesbar."
  value="$(cat "$file")"
  [ -n "$value" ] || die "Die Datei '$file' ($source_var) ist leer."
  export "$target=$value"
}

generate_secrets() {
  [ ! -f "$secrets_file" ] || return 0
  echo "[Klarix] Erststart - generiere Secrets..."
  printf "Jwt__Secret=%s\nEncryption__Key=%s\n" \
    "$(head -c 48 /dev/urandom | base64 | tr -d '\n')" \
    "$(head -c 48 /dev/urandom | base64 | tr -d '\n')" \
    > "$secrets_file"
  chmod 600 "$secrets_file"
  # Tells the application that this secrets file is not a trace of an earlier installation: a data folder that holds a secrets file
  # (or signing keys) but no klarix.db and no DB_HOST is refused at the start instead of silently becoming an empty database.
  export KLARIX_SECRETS_CREATED=1
  echo "[Klarix] Secrets gespeichert in $secrets_file"
}

# Reads the generated secrets file line by line; only the two known keys are accepted and only when not already set from outside.
# DO NOT "repair" this loop: with IFS='=' a single trailing "=" of a value (keys of v2026.0.38 came from "openssl rand -base64 32") is
# dropped by dash, and the stored data was encrypted with exactly that shortened key. The reading must stay as it is.
load_secrets_file() {
  [ -f "$secrets_file" ] || return 0
  while IFS='=' read -r key value; do
    case "$key" in
      Jwt__Secret) [ -n "${Jwt__Secret:-}" ] || export Jwt__Secret="$value" ;;
      Encryption__Key) [ -n "${Encryption__Key:-}" ] || export Encryption__Key="$value" ;;
    esac
  done < "$secrets_file"
}

# Where a backup folder is mapped (/backups), the app writes its backups there; BACKUP_PATH from outside always wins. Without the mapping
# the app uses the folder backups inside the data folder.
if [ -z "${BACKUP_PATH:-}" ] && [ -d "$backup_dir" ]; then
  export BACKUP_PATH="$backup_dir"
fi

# Only this script may say that it created the secrets file in this start (see generate_secrets): a value from outside is dropped.
unset KLARIX_SECRETS_CREATED

[ -d "$data_dir" ] && [ -w "$data_dir" ] || die "Der Datenordner '$data_dir' fehlt oder ist fuer Benutzer $(id -u):$(id -g) nicht beschreibbar (Besitzer/Rechte pruefen, PUID/PGID setzen)."
# Data written by earlier versions may be readable by group and others: tighten it (only what is not private yet)
# Only regular files and folders: chmod follows a symbolic link to its target, so a link in the data folder must never be passed to it.
find "$data_dir" -perm /077 \( -type f -o -type d \) -exec chmod go-rwx {} + || echo "[Klarix] WARNUNG: Nicht alle Dateien in '$data_dir' konnten auf private Rechte (600/700) gesetzt werden; Besitzer pruefen." >&2

# DB_PROVIDER is only read to refuse what can no longer work. The backend checks the same and prints the same lines (exit code 1);
# checking here as well gives the specific message before anything is written. This runs before the secrets are generated on purpose: a
# start that is refused here must not leave a new secrets file behind (the next start would take it for the trace of an earlier
# installation). "sqlite" and the old values "postgres" and "postgresql" are accepted (the backend logs once that an old PostgreSQL value
# is ignored). The shown value is the trimmed setting, control characters replaced by "?", cut to 40 characters (as in the backend).
db_provider="$(printf '%s' "${DB_PROVIDER:-}" | tr -d '\r' | sed 's/^[[:space:]]*//; s/[[:space:]]*$//')"
where_data_is="Klarix speichert seine Daten in der SQLite-Datei klarix.db im Datenordner; DB_PROVIDER entfernen."
case "$(printf '%s' "$db_provider" | tr 'A-Z' 'a-z')" in
  ''|sqlite|postgres|postgresql) ;;
  mssql|sqlserver)
    shown="$(printf '%.40s' "$db_provider" | tr -c '[:print:]' '?')"
    echo "[Klarix] Start abgebrochen: SQL Server wird nicht mehr unterstützt (DB_PROVIDER=$shown). $where_data_is" >&2
    exit 1 ;;
  *)
    shown="$(printf '%.40s' "$db_provider" | tr -c '[:print:]' '?')"
    [ "${#db_provider}" -le 40 ] || shown="$shown…"
    echo "[Klarix] Start abgebrochen: DB_PROVIDER=$shown ist kein gültiger Wert. $where_data_is" >&2
    exit 1 ;;
esac

for pair in DB_PASSWORD:DB_PASSWORD_FILE Jwt__Secret:JWT_SECRET_FILE Encryption__Key:ENCRYPTION_KEY_FILE; do
  file_secret "${pair%%:*}" "${pair#*:}"
done

if [ -z "${Jwt__Secret:-}" ] || [ -z "${Encryption__Key:-}" ]; then
  if [ ! -f "$secrets_file" ] && [ -f "$legacy_secrets_file" ]; then
    secrets_file="$legacy_secrets_file"
    echo "[Klarix] Verwende vorhandene fluxo_secrets.env (Installation vor der Umbenennung)."
  fi
  generate_secrets
  load_secrets_file
fi

echo "[Klarix] Starte App (Benutzer $(id -u):$(id -g))..."
exec dotnet Klarix.Api.dll "$@"
