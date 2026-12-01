# A build that starts, migrates the database and then never answers where the health check looks: the app listens on port 81
# instead of 80. The updater must notice (health timeout), swap the database back to the verified copy and restore the old image.
# Built by scripts/build-images.sh from the good "new" image; only this layer is different.
#
#   docker build -f broken.Dockerfile --build-arg BASE=<new image> --build-arg VERSION_RELEASE=v2026.12.13 --build-arg VERSION_ID=v2026.12.13.0.89 ...
ARG BASE
FROM ${BASE}
ARG VERSION_RELEASE
ARG VERSION_ID
# Both lines of version.txt, so the app reports the broken build's own version (the base image says it is "new").
RUN printf '%s\n%s\n' "${VERSION_RELEASE}" "${VERSION_ID}" > /app/version.txt
# The one change that breaks it: Kestrel binds 81, the container's health check and the updater's probe talk to 80.
ENV ASPNETCORE_HTTP_PORTS=81
