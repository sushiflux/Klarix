# Image of the Klarix updater: the small program that installs a new Klarix version in a Docker Compose installation
# (backup, pull, replace only the app container, health check, rollback). Built from the repository root:
#
#   docker build -f updater/Dockerfile --build-arg KLARIX_CHANNEL=nightly -t klarix-updater .
#
# The program is self-contained .NET (no runtime in the image), published for musl; it drives the official docker CLI and the Compose
# plugin, both copied in from their official image. The app's data is one SQLite file: the updater reads, copies and restores it with
# its own program, started as a short-lived helper container of this same image ("klarix-updater db <verb>", no network, as the app's
# user), so the image needs no database tools. Everything is pinned by digest: the updater holds the Docker socket, so what runs inside
# it must not change without a commit. Refresh the digests together with the other dependency checks (a stale pin shows up as a
# fixable finding in the Trivy scan of the release workflow). A new digest of the Docker image or a new version of the SQLite packages
# also needs new licence texts: updater/licenses/ (README.txt there) and scripts/notices/updater-image.json.

# Release channel of this build: release | beta | nightly. CI passes it from the tag, the program reports it in its heartbeat.
ARG KLARIX_CHANNEL=release

# Docker CLI 29 and the Compose plugin (static binaries) from the official image; same source the "docker" image documents.
FROM docker:29-cli@sha256:7033d6e9290fd5ef08d3844decb87257ec87670a62865d5be57f8fa10bbb3a08 AS docker-cli

# Build stage: runs on the build machine's own architecture and cross-publishes for the target (no native AOT, so no cross toolchain).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG TARGETARCH
WORKDIR /src
# The project file and its lock file first, so that the restore layer is cached until a package changes. The restore is locked: exactly the
# packages of packages.lock.json, checked by content hash (NU1004 = the lock file does not match the project file: run "dotnet restore" on the
# development machine and commit it). The same publish properties are given to the restore: a restore without them would break "--no-restore"
# below. The runtime is a property and not "-r", because "dotnet restore -r" replaces the list of runtimes the lock file was made for.
COPY Directory.Build.props ./
COPY updater/Klarix.Updater.csproj updater/packages.lock.json updater/
RUN case "$TARGETARCH" in \
      amd64) rid=linux-musl-x64 ;; \
      arm64) rid=linux-musl-arm64 ;; \
      *) echo "Unsupported architecture: $TARGETARCH" >&2; exit 1 ;; \
    esac \
 && echo "$rid" > /rid \
 && dotnet restore updater/Klarix.Updater.csproj --locked-mode -p:RuntimeIdentifier="$rid" -p:PublishSingleFile=true -p:PublishTrimmed=true
# The updater compiles the version order and the update protocol of the app (one source of truth), and reads version.txt.
COPY backend/Versioning/ backend/Versioning/
COPY updater/src/ updater/src/
COPY version.txt /src/version.txt
# AssemblyName gives the executable the fixed name /app/klarix-updater that the updater itself and the compose file refer to.
# The native SQLite library (libe_sqlite3.so of the NuGet package SQLite) is not bundled into the single file: the publish puts it next
# to the program, which loads it from there. The build fails without it.
RUN dotnet publish updater/Klarix.Updater.csproj -c Release -r "$(cat /rid)" --self-contained --no-restore \
      -p:PublishSingleFile=true -p:PublishTrimmed=true -p:InvariantGlobalization=true -p:DebugType=none -p:AssemblyName=klarix-updater \
      -o /out \
 && test -x /out/klarix-updater \
 && test -s /out/libe_sqlite3.so
# The runtime pack that a self-contained publish bundles carries the licence and the third-party notices of the .NET runtime. A single-file
# publish does not copy them out, so they are taken from the pack and shipped as /app/licenses/dotnet-runtime. The build fails without them.
RUN mkdir -p /licenses/dotnet-runtime \
 && for f in LICENSE.TXT THIRD-PARTY-NOTICES.TXT; do \
      src="$(find / -xdev -ipath "*/microsoft.netcore.app.runtime.$(cat /rid)/*/$f" 2>/dev/null | head -1)"; \
      test -s "$src" || { echo "$f of the .NET runtime pack for $(cat /rid) not found" >&2; exit 1; }; \
      cp "$src" "/licenses/dotnet-runtime/$f"; \
    done

# Runtime stage.
FROM alpine:3.24@sha256:f59abe656b692d901e184be3445e084786602108599d2a51d229c0f5a48c71bf AS runtime
ARG KLARIX_CHANNEL
# setpriv: the privilege drop of the entrypoint (the BusyBox applet cannot switch user or groups).
# libstdc++, libgcc: what a self-contained .NET single file needs on musl (OpenSSL, zlib and the CA bundle are already in Alpine's base).# "apk upgrade" first: the pinned base image is a snapshot, and security fixes of Alpine packages (OpenSSL) reach the repository before
# the next base image is pinned.
RUN apk upgrade --no-cache \
 && apk add --no-cache setpriv libstdc++ libgcc \
 && mkdir -p /app /update /state /backups /project

COPY --from=docker-cli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=docker-cli /usr/local/libexec/docker/cli-plugins/docker-compose /usr/local/libexec/docker/cli-plugins/docker-compose

WORKDIR /app
COPY --from=build /out/klarix-updater /app/klarix-updater
# Readable for every user: the helper container runs the program as the app's PUID:PGID.
COPY --from=build --chmod=644 /out/libe_sqlite3.so /app/libe_sqlite3.so
COPY --from=build /src/version.txt /app/version.txt
COPY --chmod=644 LICENSE NOTICE THIRD-PARTY-NOTICES.md /app/
# The licence texts of everything bundled besides the updater (list: THIRD-PARTY-NOTICES.md, section "Updater image"), readable by every user.
COPY --chmod=a=rX,u+w updater/licenses/ /app/licenses/
COPY --from=build --chmod=a=rX,u+w /licenses/dotnet-runtime/ /app/licenses/dotnet-runtime/
COPY updater/entrypoint.sh /app/entrypoint.sh
# A checkout with CRLF line endings would break the shebang inside the container; the licence texts are plain files, not programs
RUN sed -i 's/\r$//' /app/entrypoint.sh && chmod 755 /app/entrypoint.sh \
 && find /app/licenses -type f -exec chmod 644 {} +

# HOME and the Docker client's config folder are on the RAM disk: the root file system is read-only in the hardened setup.
ENV HOME=/tmp
ENV DOCKER_CONFIG=/tmp/.docker
ENV KLARIX_CHANNEL=$KLARIX_CHANNEL
# No diagnostics socket: nothing may connect to this process.
ENV DOTNET_EnableDiagnostics=0

# The entrypoint starts as root only to hand /update, /state and /backups to PUID:PGID and to read the group of the Docker socket,
# then drops privileges and refuses UID/GID 0. Run it with: --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN
# --cap-add SETUID --cap-add SETGID --read-only --tmpfs /tmp. With "--init" (Compose: "init: true") Docker's tini is the root PID 1 and
# needs one more capability to pass "docker stop" on to the program that runs as PUID: --cap-add KILL. There is no EXPOSE: the updater
# has no listener.
HEALTHCHECK --interval=30s --timeout=10s --start-period=20s --retries=3 CMD ["/app/entrypoint.sh", "healthcheck"]
ENTRYPOINT ["/app/entrypoint.sh"]
CMD ["run"]
