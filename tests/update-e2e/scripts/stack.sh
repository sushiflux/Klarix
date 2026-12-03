#!/usr/bin/env bash
# The test installation: a customer Compose stack (deploy/compose/compose.yaml as exported by build-images.sh) running the OLD version
# with the updater enabled, plus the fake release feed. Compose project "klarix-upd-e2e", app on 127.0.0.1:5323.
# The app keeps its data in the SQLite file in the volume "data"; there is no database service.
#
# E2E_STACK=legacy (transition scenario): the stack of the last release that ran on PostgreSQL instead, from the exported tag
# (scripts/build-images.sh legacy): its Compose file with the postgres service and its updater (protocol 1), pinned by KLARIX_TAG to that
# release. The next "up" refuses a project folder that was made for the other kind (run scripts/teardown.sh in between).
#
#   stack.sh up            prepare the project folder, start the feed, then the stack; waits until the app is healthy
#   stack.sh down          stop and remove the containers, keep the volumes (the data survives for the next "up")
#   stack.sh reset-images  after an update: remove the local channel and rollback tags of the app and updater images and pull the channel tags again
#                          from the registry (which still holds the OLD build under "nightly"), so the next "up" starts the old version again
#   stack.sh status        container state
#   stack.sh logs [svc]    follow the logs (default: all)
#   stack.sh compose ...   any docker compose command for this project (for tests)
#   stack.sh lcompose ...  the same through the helper container with Linux paths (E2E_LINUX_PATHS=1): use it for commands that create containers
#   stack.sh env           print the generated .env (the legacy stack's holds its random database password)
#
# Environment: E2E_FEED (scenario the feed serves after "up", default "new", or "transition" for the legacy stack), E2E_STACK (current|legacy),
# E2E_APP_PORT (default 5323).
# Removing the stack's volumes and containers for good is scripts/teardown.sh, never this script.
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker

# E2E_LINUX_PATHS=1 (Docker Desktop on Windows): Compose normally records the Windows folder as the project's working directory, a path the updater's
# self-update cannot use (it needs a Linux host path without spaces). With this switch "up" runs Compose from a throwaway container (the updater image
# has the docker CLI and the Compose plugin) with the folder given as /run/desktop/mnt/host/<drive>/..., the Linux form of the same folder, so the
# containers carry the labels and mount sources a Linux host would produce. The folder itself must be free of spaces (set E2E_WORK).
linux_project_dir() {
  local w; w="$(host_path "$E2E_PROJECT_DIR")"
  case "$w" in [A-Za-z]:/*) ;; *) die "E2E_LINUX_PATHS=1 needs a Windows drive path, got $w" ;; esac
  case "$w" in *" "*) die "the project folder $w contains a space: set E2E_WORK to a folder without spaces." ;; esac
  printf '/run/desktop/mnt/host/%s%s' "$(printf '%s' "${w:0:1}" | tr 'A-Z' 'a-z')" "${w:2}"
}

# Any Compose command through the helper container (Linux paths, see above)
compose_helper() {
  local lp w kv envargs=(); lp="$(linux_project_dir)"; w="$(host_path "$E2E_PROJECT_DIR")"
  # E2E_HELPER_ENV="PUID=1001 PGID=1001": variables for this one Compose call (they beat the project's .env, like a shell variable would)
  for kv in ${E2E_HELPER_ENV:-}; do envargs+=(-e "$kv"); done
  docker run --rm --user 0 --entrypoint docker -v /var/run/docker.sock:/var/run/docker.sock -v "$w:$lp" "${envargs[@]}"     "${E2E_REGISTRY}/klarix-updater:${E2E_CHANNEL}" compose --project-name "$E2E_PROJECT" --project-directory "$lp"     -f "$lp/compose.yaml" -f "$lp/compose.e2e.yml" "$@"
}

# compose up: from this shell, or from the helper container (E2E_LINUX_PATHS=1)
compose_up() { # service...
  if [ "${E2E_LINUX_PATHS:-0}" != "1" ]; then compose up -d "$@"; return; fi
  compose_helper up -d "$@"
}

project_running() { [ -n "$(docker ps -q --filter "label=com.docker.compose.project=${E2E_PROJECT}" | head -1)" ]; }

registry_has() { # repository tag
  curl -fsS "http://127.0.0.1:${E2E_REGISTRY_PORT}/v2/$1/tags/list" 2>/dev/null | grep -q "\"$2\""
}

# "legacy" (the PostgreSQL release of the transition scenario) or "current" (SQLite)
stack_kind() { if [ "${E2E_STACK:-current}" = "legacy" ]; then echo legacy; else echo current; fi; }

prepare_project() {
  local kind; kind="$(stack_kind)"
  local compose_src="$E2E_WORK/src-old/deploy/compose/compose.yaml" tag="$E2E_CHANNEL"
  if [ "$kind" = "legacy" ]; then
    compose_src="$E2E_WORK/src-legacy/deploy/compose/compose.yaml"
    [ -f "$E2E_WORK/legacy-id" ] || die "no legacy build yet: run scripts/build-images.sh legacy first."
    tag="$(tag_of "$(cat "$E2E_WORK/legacy-id")")"
  fi
  [ -f "$compose_src" ] || die "no exported compose file at $compose_src: run scripts/build-images.sh first (deploy/compose/compose.yaml must exist in its source)."
  mkdir -p "$E2E_PROJECT_DIR"
  if [ -f "$E2E_PROJECT_DIR/.stack-kind" ] && [ "$(cat "$E2E_PROJECT_DIR/.stack-kind")" != "$kind" ]; then
    die "the project folder was made for a '$(cat "$E2E_PROJECT_DIR/.stack-kind")' stack, this is a '$kind' one: run scripts/teardown.sh first."
  fi
  printf '%s' "$kind" > "$E2E_PROJECT_DIR/.stack-kind"
  cp "$compose_src" "$E2E_PROJECT_DIR/compose.yaml"
  cp "$E2E_DIR/compose.e2e.yml" "$E2E_PROJECT_DIR/compose.e2e.yml"
  # Docker Desktop shows the Docker socket as /run/host-services/docker.proxy.sock instead of the path of the compose file; the updater compares the
  # two when it replaces itself, so on Docker Desktop (E2E_LINUX_PATHS=1) the compose file must name the path Docker reports.
  local socket_line=""
  [ "${E2E_LINUX_PATHS:-0}" = "1" ] && socket_line="DOCKER_SOCKET=/run/host-services/docker.proxy.sock"
  # Only the PostgreSQL stack has a database password: random per stack, never reused. Created once, because the database keeps it in its volume.
  local pg_line="# SQLite: no database password"
  [ "$kind" = "legacy" ] && pg_line="POSTGRES_PASSWORD=$(random_hex 48)"
  if [ ! -f "$E2E_PROJECT_DIR/.env" ]; then
    umask 077
    cat > "$E2E_PROJECT_DIR/.env" <<EOF
# Generated by scripts/stack.sh for the update end-to-end test (${kind} stack).
${pg_line}
KLARIX_TAG=${tag}
KLARIX_BIND=127.0.0.1
KLARIX_PORT=${E2E_APP_PORT}
# The browser of the UI test (Playwright in a container) reaches the app as host.docker.internal.
ALLOWED_HOSTS=host.docker.internal
PUID=1000
PGID=1000
COMPOSE_PROFILES=updater
COMPOSE_FILE=compose.yaml:compose.e2e.yml
E2E_REGISTRY=${E2E_REGISTRY}
KLARIX_BACKUP_DIR=./backups
UPDATER_HEALTH_TIMEOUT=${UPDATER_HEALTH_TIMEOUT:-90}
${socket_line}
EOF
  fi
}

wait_healthy() { # service seconds
  local id state
  for _ in $(seq 1 "$2"); do
    id="$(compose ps -q "$1" | head -1)"
    if [ -n "$id" ]; then
      state="$(docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$id")"
      [ "$state" = "healthy" ] && return 0
    fi
    sleep 1
  done
  compose logs --tail 40 "$1" >&2 || true
  die "service $1 is not healthy after $2 seconds."
}

cmd_up() {
  need curl
  if ! project_running && port_taken "$E2E_APP_PORT"; then
    die "port ${E2E_APP_PORT} on 127.0.0.1 is held by another program (not the stack ${E2E_PROJECT}). Stop it or set E2E_APP_PORT."
  fi
  bash "$E2E_DIR/scripts/registry.sh" up
  if [ "$(stack_kind)" = "legacy" ]; then
    [ -f "$E2E_WORK/legacy-id" ] || die "no legacy build yet: run scripts/build-images.sh legacy first."
    local legacy_tag; legacy_tag="$(tag_of "$(cat "$E2E_WORK/legacy-id")")"
    registry_has klarix "$legacy_tag" || die "the registry has no klarix:${legacy_tag} - run scripts/build-images.sh legacy first."
    registry_has klarix-updater "$legacy_tag" || die "the registry has no klarix-updater:${legacy_tag} - run scripts/build-images.sh legacy first (the tag needs updater/Dockerfile)."
    registry_has klarix "$(tag_of "$E2E_T_ID")" || die "the registry has no klarix:$(tag_of "$E2E_T_ID") - run scripts/build-images.sh trans first."
  else
    registry_has klarix "$(tag_of "$E2E_OLD_ID")" || die "the registry has no klarix:$(tag_of "$E2E_OLD_ID") - run scripts/build-images.sh first."
    registry_has klarix "$E2E_CHANNEL" || die "the registry has no klarix:${E2E_CHANNEL} - run scripts/build-images.sh first."
    registry_has klarix-updater "$E2E_CHANNEL" || die "the registry has no klarix-updater:${E2E_CHANNEL} - run scripts/build-images.sh first (the updater needs updater/Klarix.Updater.csproj)."
  fi
  prepare_project
  # The feed first and filled, so the app's first check (30 seconds after its start) finds a list.
  compose_up feed
  wait_healthy feed 60
  bash "$E2E_DIR/scripts/feed.sh" set "${E2E_FEED:-$([ "$(stack_kind)" = "legacy" ] && echo transition || echo new)}"
  compose_up
  wait_healthy klarix 180
  info "stack ${E2E_PROJECT} is up: http://127.0.0.1:${E2E_APP_PORT} (setup code: stack.sh logs klarix, line \"Ersteinrichtung offen\")"
}

cmd_down() {
  [ -f "$E2E_PROJECT_DIR/compose.yaml" ] || { info "no project folder, nothing to stop"; return 0; }
  compose down --remove-orphans
}

cmd_reset_images() {
  project_running && die "the stack is running: stack.sh down first."
  local repo tag
  for repo in klarix klarix-updater; do
    for tag in "$E2E_CHANNEL" klarix-rollback; do docker image rm "${E2E_REGISTRY}/${repo}:${tag}" >/dev/null 2>&1 || true; done
    docker pull -q "${E2E_REGISTRY}/${repo}:${E2E_CHANNEL}" >/dev/null
    info "${repo}:${E2E_CHANNEL} is the registry's again: $(docker image inspect -f '{{.Id}}' "${E2E_REGISTRY}/${repo}:${E2E_CHANNEL}")"
  done
}

case "${1:-}" in
  reset-images) cmd_reset_images ;;
  up) cmd_up ;;
  down) cmd_down ;;
  status) compose ps ;;
  logs) shift; compose logs -f "$@" ;;
  compose) shift; compose "$@" ;;
  lcompose) shift; compose_helper "$@" ;;
  env) cat "$E2E_PROJECT_DIR/.env" ;;
  *) echo "usage: stack.sh up|down|status|logs [service]|compose ...|env" >&2; exit 2 ;;
esac
