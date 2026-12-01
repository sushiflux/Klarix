#!/usr/bin/env bash
# The local test registry (distribution "registry:3") on 127.0.0.1:5329. Nothing is ever pushed anywhere else.
#   registry.sh up       start it (or keep it running); refuses when a foreign program holds the port
#   registry.sh down     stop and remove the container; the images stay in the volume
#   registry.sh status   print what is running and what the registry holds
#   registry.sh purge    like down, and delete the volume (and with it every image pushed to it)
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker
need curl

is_ours() { [ "$(docker ps -q --filter "name=^${E2E_REGISTRY_NAME}\$")" != "" ]; }

wait_ready() {
  for _ in $(seq 1 30); do
    if [ "$(curl -s -o /dev/null -w '%{http_code}' "http://127.0.0.1:${E2E_REGISTRY_PORT}/v2/" || true)" = "200" ]; then return 0; fi
    sleep 1
  done
  docker logs "$E2E_REGISTRY_NAME" 2>&1 | tail -20 >&2 || true
  die "the registry did not answer on 127.0.0.1:${E2E_REGISTRY_PORT} within 30 seconds."
}

cmd_up() {
  if is_ours; then wait_ready; info "registry already running on 127.0.0.1:${E2E_REGISTRY_PORT}"; return 0; fi
  if port_taken "$E2E_REGISTRY_PORT"; then
    die "port ${E2E_REGISTRY_PORT} on 127.0.0.1 is held by another program (not the container ${E2E_REGISTRY_NAME}). Stop it or set E2E_REGISTRY_PORT."
  fi
  docker rm -f "$E2E_REGISTRY_NAME" >/dev/null 2>&1 || true
  docker volume create "$E2E_REGISTRY_VOLUME" >/dev/null
  # Hardened like every container here: no capabilities, no new privileges, read-only root file system, loopback only.
  docker run -d --name "$E2E_REGISTRY_NAME" --restart no \
    -p "127.0.0.1:${E2E_REGISTRY_PORT}:5000" \
    -v "${E2E_REGISTRY_VOLUME}:/var/lib/registry" \
    --security-opt no-new-privileges:true --cap-drop ALL --read-only --tmpfs /tmp \
    "$E2E_REGISTRY_IMAGE" >/dev/null
  wait_ready
  info "registry up on 127.0.0.1:${E2E_REGISTRY_PORT} (volume ${E2E_REGISTRY_VOLUME})"
}

cmd_down() {
  if docker ps -a -q --filter "name=^${E2E_REGISTRY_NAME}\$" | grep -q .; then
    docker rm -f "$E2E_REGISTRY_NAME" >/dev/null
    info "registry container removed (images stay in volume ${E2E_REGISTRY_VOLUME})"
  else
    info "registry container not present"
  fi
}

cmd_status() {
  if is_ours; then
    info "container ${E2E_REGISTRY_NAME}: running"
    curl -fsS "http://127.0.0.1:${E2E_REGISTRY_PORT}/v2/_catalog" || true
    echo
    for repo in klarix klarix-updater; do
      printf '%s tags: ' "$repo"; curl -fsS "http://127.0.0.1:${E2E_REGISTRY_PORT}/v2/${repo}/tags/list" 2>/dev/null || printf 'none'; echo
    done
  else
    info "container ${E2E_REGISTRY_NAME}: not running"
  fi
}

cmd_purge() {
  cmd_down
  if docker volume ls -q --filter "name=^${E2E_REGISTRY_VOLUME}\$" | grep -q .; then
    info "removing volume ${E2E_REGISTRY_VOLUME} (every image pushed to the test registry)"
    docker volume rm "$E2E_REGISTRY_VOLUME" >/dev/null
  fi
}

case "${1:-}" in
  up) cmd_up ;;
  down) cmd_down ;;
  status) cmd_status ;;
  purge) cmd_purge ;;
  *) echo "usage: registry.sh up|down|status|purge" >&2; exit 2 ;;
esac
