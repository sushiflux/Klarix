#!/usr/bin/env bash
# Shared settings and helpers of the update end-to-end harness. Sourced by the other scripts, never run on its own.
#
# Everything this harness creates carries the prefix "klarix-upd-e2e" (Compose project, containers, volumes, networks, image tags),
# so it can never touch the dev stack (project "klarix", ports 5320-5322), the standing e2e stack (ports 5326-5328) or a data volume.

[ -n "${BASH_VERSION:-}" ] || { echo "This script needs bash." >&2; exit 2; }

E2E_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ROOT="$(cd "$E2E_DIR/../.." && pwd)"

# Names and ports: the test app on 5323 and the registry on 5329 (both in the project's reserved
# block 5320-5329). Both are published on 127.0.0.1 only; scripts/check.sh asserts the numbers and the binding.
E2E_PROJECT="${E2E_PROJECT:-klarix-upd-e2e}"
E2E_REGISTRY_PORT="${E2E_REGISTRY_PORT:-5329}"
E2E_APP_PORT="${E2E_APP_PORT:-5323}"
E2E_REGISTRY_NAME="klarix-upd-e2e-registry"
E2E_REGISTRY_VOLUME="klarix-upd-e2e-registry"
# The registry the test stack pulls from, as the Docker daemon sees it ("localhost" is exempt from the HTTPS requirement).
E2E_REGISTRY="localhost:${E2E_REGISTRY_PORT}"

# Pinned by digest, like everything the product ships (refresh them together with the other dependency checks).
E2E_REGISTRY_IMAGE="registry:3@sha256:82f6ff4a7f982960c8aa51617fea3aabc485df6e55cce80d22deb1de36f1bc3c"
E2E_FEED_IMAGE="caddy:2-alpine@sha256:003a97808e781aa9f7e75cc2f43d34d461099031faf5e20faefb9f61126836f0"

# Fake versions. Old < new < broken; all three are nightly builds (the channel tag of the installation is "nightly").
E2E_OLD_RELEASE="v2026.12.1";  E2E_OLD_ID="v2026.12.1.0.1"
E2E_NEW_RELEASE="v2026.12.12"; E2E_NEW_ID="v2026.12.12.0.88"
E2E_BAD_RELEASE="v2026.12.13"; E2E_BAD_ID="v2026.12.13.0.89"
E2E_C2_RELEASE="v2026.12.14"; E2E_C2_ID="v2026.12.14.0.90"   # later builds of "new" for a series of updates in a row
E2E_C3_RELEASE="v2026.12.15"; E2E_C3_ID="v2026.12.15.0.91"
# The transition scenario (PostgreSQL release to the first SQLite release): the target is higher than the legacy tag (LAST_POSTGRES_TAG of
# .github/workflows/ci.yml, which is v2026.12.13.0.80 or newer), so it is far above every other fake version.
E2E_T_RELEASE="v2026.12.20"; E2E_T_ID="v2026.12.20.0.100"
E2E_CHANNEL="nightly"
E2E_SOURCE_URL="https://github.com/sushiflux/Klarix"

# Scratch area (git-ignored): exports of the source, the project folder of the test stack, generated files.
E2E_WORK="${E2E_WORK:-$E2E_DIR/.run}"
E2E_PROJECT_DIR="$E2E_WORK/project"
# The scratch folder is deleted and rewritten by the scripts: refuse a location that is not clearly this harness's own.
case "$E2E_WORK" in
  */update-e2e/.run|*klarix-upd-e2e*) ;;
  *) echo "[update-e2e] ERROR: E2E_WORK must end in update-e2e/.run or contain klarix-upd-e2e (is: $E2E_WORK)." >&2; exit 1 ;;
esac

info() { echo "[update-e2e] $*"; }
warn() { echo "[update-e2e] WARNING: $*" >&2; }
die() { echo "[update-e2e] ERROR: $*" >&2; exit 1; }

need() { command -v "$1" >/dev/null 2>&1 || die "'$1' is required but not installed."; }

# Git Bash on Windows rewrites arguments that look like POSIX paths; Docker must get them untouched.
export MSYS_NO_PATHCONV=1
export MSYS2_ARG_CONV_EXCL="*"

# A host path in the form the Docker CLI understands (C:/... on Windows, unchanged elsewhere).
host_path() {
  if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else printf '%s' "$1"; fi
}

# The repository root in the form native programs (git, docker) understand.
ROOT_HOST="$(host_path "$ROOT")"

# A real connect, never a lookup: true when something answers on 127.0.0.1:<port>.
port_taken() {
  (exec 3<>"/dev/tcp/127.0.0.1/$1") 2>/dev/null
}

# The version without the leading "v": the image tag of a version.
tag_of() { printf '%s' "${1#v}"; }

# Random lowercase hex, no external tool needed.
random_hex() { head -c "$(( $1 / 2 ))" /dev/urandom | od -An -tx1 | tr -d ' \n'; }

# Runs Compose for the test stack: own project name, own project folder, both compose files.
compose() {
  docker compose --project-name "$E2E_PROJECT" --project-directory "$(host_path "$E2E_PROJECT_DIR")" \
    -f "$(host_path "$E2E_PROJECT_DIR")/compose.yaml" -f "$(host_path "$E2E_PROJECT_DIR")/compose.e2e.yml" "$@"
}
