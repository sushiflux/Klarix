#!/bin/bash
# Probe for the image HEALTHCHECK: a plain HTTP request to /api/health on the loopback interface. It needs no extra tool in the image
# (bash's /dev/tcp is enough, curl and wget are not installed).
port="${FLUXO_HEALTH_PORT:-80}"
exec 3<>"/dev/tcp/127.0.0.1/$port" || exit 1
printf 'GET /api/health HTTP/1.0\r\nHost: localhost\r\nConnection: close\r\n\r\n' >&3
IFS= read -r -t 4 status <&3 || exit 1
case "$status" in
  "HTTP/1."?" 200"*) exit 0 ;;
esac
exit 1
