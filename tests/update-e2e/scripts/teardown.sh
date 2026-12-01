#!/usr/bin/env bash
# Removes what the update end-to-end test created, and only that: the Compose project "klarix-upd-e2e" with its volumes, the images
# tagged localhost:5329/klarix*, optionally the test registry, and the scratch folder. The dev stack (project "klarix"), the standing
# e2e stack and every "fluxo-pgdata*" volume are never matched: everything is selected by the project label or the exact prefix.
#
#   teardown.sh              the stack (containers, volumes, network) and the scratch folder
#   teardown.sh --registry   additionally the registry container, its volume (all pushed images) and the local registry image tags
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker

with_registry=0
[ "${1:-}" = "--registry" ] && with_registry=1

# The project name is never taken from the environment here: only the fixed names of this harness are removed.
project="klarix-upd-e2e"
[ "$E2E_PROJECT" = "$project" ] || warn "E2E_PROJECT is '$E2E_PROJECT'; tearing down the project of that name."
project="$E2E_PROJECT"
case "$project" in klarix-upd-e2e*) ;; *) die "refusing to remove project '$project' (not a klarix-upd-e2e project)." ;; esac

volumes="$(docker volume ls -q --filter "label=com.docker.compose.project=${project}")"
containers="$(docker ps -a --format '{{.Names}}' --filter "label=com.docker.compose.project=${project}")"
info "containers of project ${project}: ${containers:-none}"
info "volumes of project ${project} that will be DELETED with their data: ${volumes:-none}"

if [ -n "$containers" ] || [ -n "$volumes" ]; then
  docker compose --project-name "$project" down --volumes --remove-orphans
fi
# A volume of the project that no container referenced any more
for v in $(docker volume ls -q --filter "label=com.docker.compose.project=${project}"); do docker volume rm "$v" >/dev/null; done

# Helper containers the updater may have started (self-update); selected by the prefix only
for c in $(docker ps -a --format '{{.Names}}' | grep -E '^klarix-upd-e2e' | grep -v "^${E2E_REGISTRY_NAME}\$" || true); do
  info "removing leftover container $c"
  docker rm -f "$c" >/dev/null
done

if [ "$with_registry" = "1" ]; then
  bash "$E2E_DIR/scripts/registry.sh" purge
  for image in $(docker image ls --format '{{.Repository}}:{{.Tag}}' | grep -E "^${E2E_REGISTRY}/klarix(-updater)?:" || true); do
    docker image rm "$image" >/dev/null || true
  done
  info "local image tags ${E2E_REGISTRY}/klarix* removed"
fi

# The scratch folder is inside this harness (checked in lib.sh)
if [ -d "$E2E_WORK" ]; then rm -rf "$E2E_WORK"; info "scratch folder removed"; fi
info "teardown of ${project} done"
