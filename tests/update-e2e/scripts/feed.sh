#!/usr/bin/env bash
# Replaces the release list the fake feed serves. The file is written next to the final name and renamed, so a reader never sees
# half a file.
#   feed.sh set <scenario|tag,tag,...>    scenarios: none, old-only, new, broken, newer, downgrade (see feed/feed.ts)
#   feed.sh show                          print what is served right now
#
# The feed is the "feed" service of the test stack; FEED_PROJECT selects another project (scripts/check.sh uses its own).
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker
need node

project="${FEED_PROJECT:-$E2E_PROJECT}"
dest_dir="/srv/repos/sushiflux/Klarix"

feed_container() {
  local id
  id="$(docker ps -q --filter "label=com.docker.compose.project=${project}" --filter "label=com.docker.compose.service=feed" | head -1)"
  [ -n "$id" ] || die "the feed service of project ${project} is not running (scripts/stack.sh up)."
  printf '%s' "$id"
}

case "${1:-}" in
  set)
    [ -n "${2:-}" ] || die "usage: feed.sh set <scenario|tag,tag,...>"
    tmp="$(mktemp -d)"
    trap 'rm -rf "$tmp"' EXIT
    node "$(host_path "$E2E_DIR")/feed/feed.ts" "$2" "$(host_path "$tmp")/releases"
    c="$(feed_container)"
    docker exec "$c" mkdir -p "$dest_dir"
    docker cp "$(host_path "$tmp/releases")" "$c:$dest_dir/releases.next"
    docker exec "$c" mv "$dest_dir/releases.next" "$dest_dir/releases"
    info "feed now serves: $2"
    ;;
  show)
    c="$(feed_container)"
    docker exec "$c" wget -q -O - "http://127.0.0.1:80/repos/sushiflux/Klarix/releases?per_page=30"
    ;;
  *)
    echo "usage: feed.sh set <scenario|tag,tag,...> | show" >&2
    exit 2
    ;;
esac
