# A later version of an image that already exists, for the series of one-click updates in a row (old -> new -> chain2 -> chain3): the same
# program with another version.txt and other version labels. Used for the app image and for the updater image (both read /app/version.txt).
# Built by scripts/build-images.sh from the "new" images, never from the repository.
#
#   docker build -f rebrand.Dockerfile --build-arg BASE=<image> --build-arg VERSION_RELEASE=v2026.12.14 --build-arg VERSION_ID=v2026.12.14.0.90 ...
ARG BASE
FROM ${BASE}
ARG VERSION_RELEASE
ARG VERSION_ID
RUN printf '%s\n%s\n' "${VERSION_RELEASE}" "${VERSION_ID}" > /app/version.txt
