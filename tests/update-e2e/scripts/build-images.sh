#!/usr/bin/env bash
# Builds the images of the update end-to-end test from a scratch export of the source and pushes them to the local test registry
# (127.0.0.1:5329) only. The build never runs in the working tree itself, always on a scratch export of it (src-<name> in E2E_WORK).
# Two sources of that export (E2E_SOURCE_REF):
#   worktree (default, for local runs)  exactly the files git would consider part of the project right now: tracked files plus untracked
#                                       files that are not ignored, as they are on disk (uncommitted work included). Read-only for git:
#                                       it only lists files (git ls-files), never stashes, commits or touches the index. Ignored folders
#                                       (private folders, node_modules, .env, secrets, build output) never get in.
#   <commit>, HEAD, a tag (for CI)      "git archive <ref>": exactly what is committed there, nothing from the working tree.
#
#   build-images.sh [all|old|new|broken|updater|chain|legacy|trans]   (default all; one image build at a time, nothing runs in parallel)
#   build-images.sh export                            only the scratch export (src-old), nothing built; prints its folder
#   "legacy" and "trans" belong to the transition scenario (PostgreSQL to SQLite) and are not part of "all"; see tests/update-e2e/README.md
#
# Images (repository localhost:5329/klarix, tag = version without "v"):
#   old      v2026.12.1.0.1   the installed version; also tagged "nightly", the channel tag of the test installation
#   new      v2026.12.12.0.88 a higher version plus one test-only migration (a marker table), so an update really migrates
#   broken   v2026.12.13.0.89 "new" with the app on port 81: it migrates, never gets healthy, the updater must roll back
#   chain    v2026.12.14.0.90 and v2026.12.15.0.91: "new" with another version (app and updater), for updates in a row (built by "all" and "chain")
#   legacy   the last release that ran on PostgreSQL (LAST_POSTGRES_TAG of .github/workflows/ci.yml), app and updater (protocol 1), built from
#            "git archive" of that tag with its own version.txt; pushed under its own version tag only (never "nightly", which stays the
#            "old" image of the other scenarios); the transition stack pins KLARIX_TAG to it
#   trans    v2026.12.20.0.100, the working tree with SQLite (app and updater, protocol 2), higher than the legacy tag: the target of the
#            transition scenario
# and localhost:5329/klarix-updater for old and new (built from the same ref; the updater reports the version of its version.txt).
#
# Environment: E2E_SOURCE_REF (default worktree; HEAD or any commit for the committed state), E2E_WORK (scratch folder, default
# tests/update-e2e/.run).
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
need docker
need git
need tar

what="${1:-all}"
case "$what" in all|old|new|broken|updater|chain|legacy|trans|export) ;; *) die "usage: build-images.sh [all|old|new|broken|updater|chain|legacy|trans|export]" ;; esac

ref="${E2E_SOURCE_REF:-worktree}"
if [ "$ref" = "worktree" ]; then
  # The label tells the truth: the base commit plus the fact that the files are the working tree's, not the commit's.
  revision="$(git -C "$ROOT_HOST" rev-parse HEAD 2>/dev/null || echo unknown)-worktree"
else
  git -C "$ROOT_HOST" rev-parse --verify --quiet "${ref}^{commit}" >/dev/null || die "'${ref}' is not a commit of this repository (use a commit, HEAD, or 'worktree' for the uncommitted working tree)."
  revision="$(git -C "$ROOT_HOST" rev-parse "${ref}^{commit}")"
fi
migration_id="20261231235959_UpdateE2eMarker"

if [ "$what" != "export" ]; then bash "$E2E_DIR/scripts/registry.sh" up; fi

mkdir -p "$E2E_WORK"

# Copies the tracked and the untracked-but-not-ignored files of the working tree into $1. git is only asked for the list.
export_worktree() { # dir
  local dir="$1" skipped=0 f
  # Files that are listed but not on disk (deleted, or outside a sparse checkout) are left out: tar would fail on them.
  while IFS= read -r -d '' f; do
    if [ -e "$ROOT/$f" ] || [ -L "$ROOT/$f" ]; then printf '%s\0' "$f"; else skipped=$((skipped + 1)); fi
  done < <(git -C "$ROOT_HOST" ls-files -z --cached --others --exclude-standard) > "$dir.list"
  # The scratch folder of this harness must never be exported into its own exports.
  if tr '\0' '\n' < "$dir.list" | grep -q '^tests/update-e2e/\.run/'; then die "tests/update-e2e/.run is not ignored by git: refusing to export it into itself."; fi
  # Nothing private may be in a build context whatever the ignore rules say: a clear stop instead of a quiet copy.
  private="$(tr '\0' '\n' < "$dir.list" | grep -E '(^|/)(intern|\.secrets|\.git|\.claude)(/|$)|(^|/)\.env($|\.)' | grep -vE '(^|/)\.env\.example$' || true)"
  if [ -n "$private" ]; then
    echo "$private" | head -5 >&2
    die "the working tree lists private-looking files (above) that git does not ignore; add them to .gitignore first."
  fi
  tar -C "$ROOT" --null -T "$dir.list" -cf - | tar -x -C "$dir"
  rm -f "$dir.list"
  if [ "$skipped" != "0" ]; then warn "$skipped listed files are not on disk (deleted or outside the sparse checkout) and are not in the export."; fi
  # .gitattributes keeps these files LF in the repository; a tool on Windows may have written CRLF into a new one. Same rule here.
  find "$dir" \( -name '*.sh' -o -name 'Dockerfile' -o -name '*.dockerignore' -o -name 'Caddyfile' -o -name 'version.txt' \) -type f -exec sed -i 's/\r$//' {} +
}

# Exports the source into $E2E_WORK/src-<name> (the working tree or the committed $ref, see above) and writes the fake version into its
# version.txt.
export_source() { # name release id
  local dir="$E2E_WORK/src-$1"
  rm -rf "$dir"
  mkdir -p "$dir"
  if [ "$ref" = "worktree" ]; then export_worktree "$dir"; else git -C "$ROOT_HOST" archive --format=tar "$ref" | tar -x -C "$dir"; fi
  printf '%s\n%s\n' "$2" "$3" > "$dir/version.txt"
  printf '%s' "$dir"
}

# Fills the array LABELS (an array, because a title may contain a space).
set_labels() { # version-tag title
  LABELS=(--label "org.opencontainers.image.version=$1" --label "org.opencontainers.image.source=$E2E_SOURCE_URL"
    --label "org.opencontainers.image.revision=$revision" --label "org.opencontainers.image.title=$2")
}

push() { # image...
  local image
  for image in "$@"; do docker push "$image" | tail -1; done
}

build_app() { # name release id extra-tag...
  local name="$1" release="$2" id="$3"; shift 3
  local tag; tag="$(tag_of "$id")"
  local dir; dir="$(export_source "$name" "$release" "$id")"
  if [ "$name" = "new" ]; then
    # The test-only migration is added to the scratch copy only; the repository never contains it. It belongs to the SQLite model: every
    # migration of the product is made for it (the PostgreSQL migrations are frozen).
    local target="$dir/backend/Data/Migrations/Sqlite"
    [ -d "$target" ] || die "the export has no $target"
    if ls "$target" | grep -E '^[0-9]{14}_[A-Za-z0-9]+[.]cs$' | sed 's/_.*//' | sort | tail -1 | awk -v id="${migration_id%%_*}" '{ exit !($1 >= id) }'; then
      die "a real migration is newer than the test migration id ${migration_id}; raise migration_id in build-images.sh."
    fi
    sed "s/__MIGRATION_ID__/${migration_id}/" "$E2E_DIR/templates/UpdateE2eMarker.cs.template" > "$target/${migration_id}.cs"
  fi
  info "building the app image ${name} (${id}) from ${revision:0:12}${ref/#worktree/ (working tree)}"
  set_labels "$tag" "Klarix"
  docker build -f "$(host_path "$dir")/Dockerfile" --build-arg "KLARIX_CHANNEL=${E2E_CHANNEL}" \
    "${LABELS[@]}" -t "${E2E_REGISTRY}/klarix:${tag}" "$(host_path "$dir")"
  local extra
  for extra in "$@"; do docker tag "${E2E_REGISTRY}/klarix:${tag}" "${E2E_REGISTRY}/klarix:${extra}"; done
  push "${E2E_REGISTRY}/klarix:${tag}"
  for extra in "$@"; do push "${E2E_REGISTRY}/klarix:${extra}"; done
}

build_broken() {
  # E2E_BROKEN_BASE_ID=<id> builds it on top of another image (the transition scenario uses the "trans" image); its own version stays E2E_BAD_ID, which is above the legacy tag.
  local base="${E2E_REGISTRY}/klarix:$(tag_of "${E2E_BROKEN_BASE_ID:-$E2E_NEW_ID}")"
  local tag; tag="$(tag_of "$E2E_BAD_ID")"
  docker image inspect "$base" >/dev/null 2>&1 || die "the base image ${base} is not built yet (build-images.sh new, or trans)."
  info "building the broken image (${E2E_BAD_ID}) on top of ${base}"
  set_labels "$tag" "Klarix"
  docker build -f "$(host_path "$E2E_DIR")/images/broken.Dockerfile" --build-arg "BASE=${base}" \
    --build-arg "VERSION_RELEASE=${E2E_BAD_RELEASE}" --build-arg "VERSION_ID=${E2E_BAD_ID}" \
    "${LABELS[@]}" -t "${E2E_REGISTRY}/klarix:${tag}" "$(host_path "$E2E_DIR")/images"
  push "${E2E_REGISTRY}/klarix:${tag}"
}

build_updater() { # name release id extra-tag...
  local name="$1" release="$2" id="$3"; shift 3
  local tag; tag="$(tag_of "$id")"
  # Always a fresh export: a leftover src-<name> of an earlier run must never be built.
  local dir; dir="$(export_source "$name" "$release" "$id")"
  if [ ! -f "$dir/updater/Klarix.Updater.csproj" ]; then
    warn "the export of ${ref} has no updater/Klarix.Updater.csproj yet: the updater image ${tag} is skipped."
    return 0
  fi
  info "building the updater image ${name} (${id}) from ${revision:0:12}"
  set_labels "$tag" "Klarix Updater"
  docker build -f "$(host_path "$dir")/updater/Dockerfile" --build-arg "KLARIX_CHANNEL=${E2E_CHANNEL}" \
    "${LABELS[@]}" -t "${E2E_REGISTRY}/klarix-updater:${tag}" "$(host_path "$dir")"
  local extra
  for extra in "$@"; do docker tag "${E2E_REGISTRY}/klarix-updater:${tag}" "${E2E_REGISTRY}/klarix-updater:${extra}"; done
  push "${E2E_REGISTRY}/klarix-updater:${tag}"
  for extra in "$@"; do push "${E2E_REGISTRY}/klarix-updater:${extra}"; done
}

# The legacy pair of the transition scenario: the last release that ran on PostgreSQL, exactly as it was tagged (git archive of the tag, never the
# working tree), with the version it reports itself. Its Compose file (with the postgres service) is the installation the update starts from.
build_legacy() {
  local tag_name; tag_name="$(sed -n 's/^  LAST_POSTGRES_TAG: *//p' "$ROOT/.github/workflows/ci.yml" | head -1 | tr -d '\r"')"
  [ -n "$tag_name" ] || die "LAST_POSTGRES_TAG is not set in .github/workflows/ci.yml."
  git -C "$ROOT_HOST" rev-parse --verify --quiet "${tag_name}^{commit}" >/dev/null || die "the tag ${tag_name} is not in this clone (git fetch --tags)."
  local dir="$E2E_WORK/src-legacy"
  rm -rf "$dir"; mkdir -p "$dir"
  git -C "$ROOT_HOST" archive --format=tar "$tag_name" | tar -x -C "$dir"
  local id; id="$(sed -n '2p' "$dir/version.txt" | tr -d '\r')"
  [ -n "$id" ] || die "the legacy source has no version id in version.txt."
  local tag; tag="$(tag_of "$id")"
  printf '%s' "$tag_name" > "$E2E_WORK/legacy-tag"
  printf '%s' "$id" > "$E2E_WORK/legacy-id"
  info "building the legacy app image from ${tag_name} (${id})"
  set_labels "$tag" "Klarix (legacy, PostgreSQL)"
  docker build -f "$(host_path "$dir")/Dockerfile" --build-arg "KLARIX_CHANNEL=${E2E_CHANNEL}" "${LABELS[@]}" \
    -t "${E2E_REGISTRY}/klarix:${tag}" "$(host_path "$dir")"
  push "${E2E_REGISTRY}/klarix:${tag}"
  if [ -f "$dir/updater/Dockerfile" ]; then
    info "building the legacy updater image (protocol 1) from ${tag_name}"
    set_labels "$tag" "Klarix Updater (legacy)"
    docker build -f "$(host_path "$dir")/updater/Dockerfile" --build-arg "KLARIX_CHANNEL=${E2E_CHANNEL}" "${LABELS[@]}" \
      -t "${E2E_REGISTRY}/klarix-updater:${tag}" "$(host_path "$dir")"
    push "${E2E_REGISTRY}/klarix-updater:${tag}"
  else
    warn "the legacy source has no updater/Dockerfile: no legacy updater image."
  fi
}

# Later versions of the "new" images (app and updater): only version.txt and the version labels differ (images/rebrand.Dockerfile).
build_chain() { # release id
  local release="$1" id="$2" kind base tag
  tag="$(tag_of "$id")"
  for kind in klarix klarix-updater; do
    base="${E2E_REGISTRY}/${kind}:$(tag_of "$E2E_NEW_ID")"
    docker image inspect "$base" >/dev/null 2>&1 || die "the image ${base} is not built yet."
    info "building ${kind} ${id} on top of ${base}"
    set_labels "$tag" "Klarix"
    docker build -f "$(host_path "$E2E_DIR")/images/rebrand.Dockerfile" --build-arg "BASE=${base}" \
      --build-arg "VERSION_RELEASE=${release}" --build-arg "VERSION_ID=${id}" "${LABELS[@]}" -t "${E2E_REGISTRY}/${kind}:${tag}" "$(host_path "$E2E_DIR")/images"
    push "${E2E_REGISTRY}/${kind}:${tag}"
  done
}

case "$what" in
  legacy)  build_legacy ;;
  trans)
    # The working tree with SQLite under a version above the legacy tag; pushed as klarix:<tag> and klarix-updater:<tag> like every other version
    build_app trans "$E2E_T_RELEASE" "$E2E_T_ID"
    build_updater trans "$E2E_T_RELEASE" "$E2E_T_ID"
    ;;
  chain)   build_chain "$E2E_C2_RELEASE" "$E2E_C2_ID"; build_chain "$E2E_C3_RELEASE" "$E2E_C3_ID" ;;
  export)  export_source old "$E2E_OLD_RELEASE" "$E2E_OLD_ID"; echo ;;
  old)     build_app old "$E2E_OLD_RELEASE" "$E2E_OLD_ID" "$E2E_CHANNEL" ;;
  new)     build_app new "$E2E_NEW_RELEASE" "$E2E_NEW_ID" ;;
  broken)  build_broken ;;
  updater) build_updater old "$E2E_OLD_RELEASE" "$E2E_OLD_ID" "$E2E_CHANNEL"; build_updater new "$E2E_NEW_RELEASE" "$E2E_NEW_ID" ;;
  all)
    build_app old "$E2E_OLD_RELEASE" "$E2E_OLD_ID" "$E2E_CHANNEL"
    build_app new "$E2E_NEW_RELEASE" "$E2E_NEW_ID"
    build_broken
    build_updater old "$E2E_OLD_RELEASE" "$E2E_OLD_ID" "$E2E_CHANNEL"
    build_updater new "$E2E_NEW_RELEASE" "$E2E_NEW_ID"
    build_chain "$E2E_C2_RELEASE" "$E2E_C2_ID"
    build_chain "$E2E_C3_RELEASE" "$E2E_C3_ID"
    ;;
esac

if [ "$what" != "export" ]; then bash "$E2E_DIR/scripts/registry.sh" status; fi
