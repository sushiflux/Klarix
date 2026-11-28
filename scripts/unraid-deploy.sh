#!/usr/bin/env bash
# unraid-deploy.sh - hand the template of a Nightly or Beta build to a test Unraid server.
#
# Only for the FIRST install of a CI-built image (green release workflow), until the app is listed in
# Community Applications: the rendered template is copied into the "Add Container" list, the user fills it
# in once, Unraid saves it as my-Klarix.xml. Later builds are never pushed from here: the user updates in the
# Docker tab ("Check for Updates", then "Update"). This script never builds an image, never touches a running
# container and never runs update_container.
#
#   UNRAID_SSH=<ssh host alias or user@host> scripts/unraid-deploy.sh install nightly|beta
#   UNRAID_SSH=<...>                          scripts/unraid-deploy.sh remove
#
# UNRAID_SSH is required and never stored in the repository.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
TEMPLATE="$ROOT/deploy/unraid/klarix.xml"
REMOTE_DIR="/boot/config/plugins/dockerMan/templates-user"
REMOTE_FILE="$REMOTE_DIR/klarix-test.xml"
SAVED_FILE="$REMOTE_DIR/my-Klarix.xml"
# Legacy: an installation from before the rename was saved under the old name; it counts as "container exists", too.
LEGACY_SAVED_FILE="$REMOTE_DIR/my-Fluxo.xml"

G='\033[0;32m'; Y='\033[1;33m'; R='\033[0;31m'; B='\033[0;34m'; N='\033[0m'
info()    { echo -e "${B}==>${N} $*"; }
success() { echo -e "${G}OK${N}  $*"; }
warn()    { echo -e "${Y}!${N}   $*"; }
error()   { echo -e "${R}FEHLER${N}  $*" >&2; exit 1; }

usage() {
  echo "Aufruf: UNRAID_SSH=<ssh-alias oder user@host> $0 install nightly|beta"
  echo "        UNRAID_SSH=<ssh-alias oder user@host> $0 remove"
  exit 2
}

[ $# -ge 1 ] || usage
[ -n "${UNRAID_SSH:-}" ] || error "UNRAID_SSH ist nicht gesetzt (SSH-Alias oder user@host des Unraid-Servers)."

case "$1" in
  install)
    [ $# -eq 2 ] || usage
    CHANNEL="$2"
    case "$CHANNEL" in nightly|beta) ;; *) error "Kanal muss nightly oder beta sein, nicht '$CHANNEL'." ;; esac
    [ -f "$TEMPLATE" ] || error "Template nicht gefunden: $TEMPLATE"

    info "Prüfe, ob der Container schon angelegt wurde..."
    if ssh "$UNRAID_SSH" "test -e '$SAVED_FILE' || test -e '$LEGACY_SAVED_FILE'"; then
      error "Auf dem Server gibt es schon $SAVED_FILE oder $LEGACY_SAVED_FILE, der Container existiert also. Updates installierst du selbst im Docker-Tab (Check for Updates, dann Update). Wenn der Container auf einen festen Tag zeigt: einmal über Edit das Repository ändern."
    fi

    # The test template follows the channel's moving tag (nightly or beta) instead of :latest.
    RENDERED="$(mktemp)"
    trap 'rm -f "$RENDERED"' EXIT
    sed "s#<Repository>\(ghcr.io/[^:<]*\):latest</Repository>#<Repository>\1:${CHANNEL}</Repository>#" "$TEMPLATE" > "$RENDERED"
    grep -q "<Repository>.*:${CHANNEL}</Repository>" "$RENDERED" || error "Repository-Tag im Template konnte nicht auf :${CHANNEL} gesetzt werden."

    info "Kopiere das Template nach $REMOTE_FILE ..."
    scp "$RENDERED" "$UNRAID_SSH:$REMOTE_FILE"
    success "Template kopiert (Repository :${CHANNEL})"
    echo ""
    echo -e "  ${Y}Nächster Schritt:${N} Unraid, Docker, Add Container, Template 'Klarix' wählen, ausfüllen, Apply."
    echo -e "  Danach die Test-Kopie entfernen (sonst lädt Edit sie statt deiner gespeicherten Einstellungen):"
    echo -e "    UNRAID_SSH=$UNRAID_SSH $0 remove"
    ;;
  remove)
    info "Entferne die Test-Kopie $REMOTE_FILE ..."
    ssh "$UNRAID_SSH" "rm -f '$REMOTE_FILE'"
    success "Test-Kopie entfernt (my-Klarix.xml und my-Fluxo.xml bleiben unberührt)"
    ;;
  *)
    usage
    ;;
esac
