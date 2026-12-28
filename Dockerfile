# Release channel of this build: release | beta | nightly. CI passes it from the tag (--build-arg KLARIX_CHANNEL=...); the app shows it
# next to the version and the frontend bakes it in.
ARG KLARIX_CHANNEL=release

# Stage 1: build the frontend. vite.config.ts reads ../version.txt, so the file sits one level above the frontend folder.
# The build stages run on the build machine's own architecture (their output does not depend on the target CPU), so a multi-arch
# build only runs the runtime stage under emulation.
FROM --platform=$BUILDPLATFORM node:26-alpine AS frontend-build
ARG KLARIX_CHANNEL
ENV KLARIX_CHANNEL=$KLARIX_CHANNEL
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm ci
COPY version.txt /src/version.txt
# The HTML manual is generated into frontend/public/handbuch by the prebuild step (scripts/docs/build-web.mjs) from the single source in
# docs/handbuch (Markdown, pictures, PDFs); it needs the logo and favicon files, too. vite.config.ts reads the product name for the page title from
# branding/branding.json. Nothing of it is committed under frontend/.
COPY branding/logo.png branding/logo-256.png branding/favicon-32.png branding/favicon.ico branding/branding.json /src/branding/
COPY docs/handbuch/ /src/docs/handbuch/
COPY scripts/docs/ /src/scripts/docs/
COPY frontend/ ./
RUN npm run build && test -s dist/handbuch/de/index.html && test -s dist/handbuch/en/index.html

# Stage 2: build the backend. The project copies version.txt, the changelogs, LICENSE, NOTICE and THIRD-PARTY-NOTICES.md (one level above backend/) into the publish output.
# The last step fails the build if proprietary Microsoft SqlClient / Azure client components ever end up in the output (guard against a
# package slipping in through a dependency; SQL Server is not supported), or debug symbols, environment files, certificates or keys.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS backend-build
WORKDIR /src/backend
# Locked restore: exactly the packages of packages.lock.json, checked by content hash. NU1004 here means that the lock file does not match the
# project file; run "dotnet restore" on the development machine and commit the changed lock file.
COPY Directory.Build.props /src/
COPY backend/*.csproj backend/packages.lock.json ./
RUN dotnet restore --locked-mode
COPY version.txt CHANGELOG*.md LICENSE NOTICE THIRD-PARTY-NOTICES.md /src/
COPY backend/ ./
RUN dotnet publish -c Release --no-restore -p:DebugType=none -o /app/publish
# The image is distributed, so the licence files must sit next to the binaries (/api/about/licenses reads THIRD-PARTY-NOTICES.md there).
RUN for f in LICENSE NOTICE THIRD-PARTY-NOTICES.md; do test -s "/app/publish/$f" || { echo "$f is missing in the publish output" >&2; exit 1; }; done
RUN if find /app/publish -type f | grep -iE '/(Microsoft[.]Data[.]SqlClient|Microsoft[.]Identity[.]Client|Microsoft[.]EntityFrameworkCore[.]SqlServer|Microsoft[.]SqlServer[.]|Azure[.](Identity|Core))'; then echo "Microsoft SqlClient / Azure client components found in the publish output" >&2; exit 1; fi
RUN if find /app/publish -type f | grep -iE '([.]pdb|/[.]env[^/]*|[.]env|[.](pfx|p12|snk|pem|key))$'; then echo "Debug symbols, environment files, certificates or keys found in the publish output" >&2; exit 1; fi

# Stage 3: runtime image (slim, no SDK)
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
ARG KLARIX_CHANNEL
# "apt-get upgrade" first: the floating aspnet:11.0 tag is a snapshot of Ubuntu that lags behind the Ubuntu security archive, and the Trivy scan of
# the release workflow fails on a fixed HIGH finding of a system package (as the updater image does with "apk upgrade").
RUN apt-get update && apt-get upgrade -y --no-install-recommends && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=backend-build /app/publish ./
COPY --from=frontend-build /src/frontend/dist ./frontend
COPY entrypoint.sh healthcheck.sh ./
# A checkout with CRLF line endings would break the shebang inside the container
RUN sed -i 's/\r$//' ./entrypoint.sh ./healthcheck.sh && chmod 755 ./entrypoint.sh ./healthcheck.sh

ENV ASPNETCORE_ENVIRONMENT=Production
# The port inside the container stays fixed; the host port is the user's mapping. Docker lets non-root processes bind it
# (net.ipv4.ip_unprivileged_port_start=0 in container namespaces); on a runtime that does not, set ASPNETCORE_HTTP_PORTS to a port above 1023.
# ASPNETCORE_HTTP_PORTS (not ASPNETCORE_URLS) is the documented way for containers: the base image already sets it to 8080, and a
# set ASPNETCORE_URLS would override it and log a warning on every start. A user-set ASPNETCORE_URLS still takes precedence.
ENV ASPNETCORE_HTTP_PORTS=80
ENV Frontend__Path=/app/frontend
ENV Jwt__Issuer=klarix-api
ENV Jwt__Audience=klarix-ui
ENV KLARIX_CHANNEL=$KLARIX_CHANNEL
# Unraid shows this icon for containers that are added without a template
LABEL net.unraid.docker.icon="https://raw.githubusercontent.com/sushiflux/unraid-templates/main/icons/klarix.png"

# The entrypoint starts as root only to hand /data to PUID:PGID (default 99:100), then drops privileges and refuses UID/GID 0.
# Run it with: --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID
# --read-only --tmpfs /tmp
VOLUME ["/data"]
EXPOSE 80
HEALTHCHECK --interval=30s --timeout=6s --start-period=60s --retries=3 CMD ["/app/healthcheck.sh"]
ENTRYPOINT ["./entrypoint.sh"]
