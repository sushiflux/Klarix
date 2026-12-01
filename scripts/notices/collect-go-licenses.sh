#!/bin/sh
# Collects the licence texts of the Go modules that are linked into a Go binary or vendored into a source tree, from the module sources
# themselves (the Go module proxy or the vendor folder), and writes one consolidated text file: every distinct licence text once, with the
# list of modules it covers. Used to refresh updater/licenses/go-modules-*.txt whenever the digest of the Docker CLI image in
# updater/Dockerfile changes. It runs in the official golang image, which has Go, a shell and wget (see the call at the end of this header).
#
#   collect-go-licenses.sh binary <binary> <output-prefix>     modules named in the binary's build info ("go version -m"), downloaded
#                                                               with "go mod download" at exactly those versions
#   collect-go-licenses.sh vendor <source-dir> <output-prefix> modules listed in <source-dir>/vendor/modules.txt, licence files read
#                                                               from the vendor folder
#
# Writes <output-prefix>.txt (consolidated texts) and <output-prefix>.tsv (module, version, licence id, file; "UNKNOWN" where no known
# text was recognised and a person has to look). Licence ids are recognised from the text by their standard wording.
#
# Call (nothing is installed on the host, the container needs network access only to the Go proxy):
#   docker run --rm -v <dir with the binary>:/in:ro -v <out dir>:/out golang:<pinned> sh /in/collect-go-licenses.sh binary /in/docker-compose /out/go-modules-docker-compose
set -eu

mode="${1:-}"; input="${2:-}"; prefix="${3:-}"
[ -n "$mode" ] && [ -n "$input" ] && [ -n "$prefix" ] || { echo "usage: collect-go-licenses.sh binary|vendor <binary|source-dir> <output-prefix>" >&2; exit 2; }

work="$(mktemp -d)"
# the Go module cache is read-only on purpose; make it writable before removing it
trap 'chmod -R u+w "$work" 2>/dev/null; rm -rf "$work"' EXIT
list="$work/modules.txt"          # module<TAB>version<TAB>directory holding its files
: > "$list"

case "$mode" in
  binary)
    export GOFLAGS=-mod=mod GOPATH="$work/gopath" GOCACHE="$work/gocache" HOME="$work"
    go version -m "$input" | awk -F'\t' '($2=="dep"||$2=="mod") && $4!="(devel)" {print $3"\t"$4}' | sort -u | while IFS="$(printf '\t')" read -r mod ver; do
      [ -n "$mod" ] || continue
      dir="$(go mod download -json "$mod@$ver" 2>/dev/null | sed -n 's/^[[:space:]]*"Dir": "\(.*\)",$/\1/p' | head -1)"
      [ -n "$dir" ] || { echo "no download for $mod@$ver" >&2; exit 1; }
      printf '%s\t%s\t%s\n' "$mod" "$ver" "$dir" >> "$list"
    done
    ;;
  vendor)
    [ -f "$input/vendor/modules.txt" ] || { echo "$input/vendor/modules.txt not found" >&2; exit 1; }
    # Only modules with at least one vendored package are part of the binary ("## explicit" modules without packages are not compiled in).
    awk '/^# / { if (mod != "" && pk > 0) print mod "\t" ver; mod = ""; pk = 0; if ($3 ~ /^v/) { mod = $2; ver = $3 }; next }
         /^## / { next }
         { pk++ }
         END { if (mod != "" && pk > 0) print mod "\t" ver }' "$input/vendor/modules.txt" | sort -u | while IFS="$(printf '\t')" read -r mod ver; do
      printf '%s\t%s\t%s\n' "$mod" "$ver" "$input/vendor/$mod" >> "$list"
    done
    ;;
  *) echo "mode must be binary or vendor" >&2; exit 2 ;;
esac

# Recognises a licence by its standard wording (first match wins; the order goes from the most to the least specific).
identify() {
  f="$1"
  if grep -q "Apache License" "$f" && grep -q "Version 2.0" "$f"; then echo "Apache-2.0"
  elif grep -q "Mozilla Public License" "$f" && grep -q "2.0" "$f"; then echo "MPL-2.0"
  elif grep -qi "GNU LESSER GENERAL PUBLIC LICENSE" "$f"; then echo "LGPL"
  elif grep -qi "GNU GENERAL PUBLIC LICENSE" "$f"; then echo "GPL"
  elif grep -q "Permission is hereby granted, free of charge" "$f"; then echo "MIT"
  elif grep -q "Permission to use, copy, modify, and/or distribute this software for any" "$f"; then echo "ISC"
  elif grep -q "Redistribution and use in source and binary forms" "$f" && grep -qi "neither the name\|names of its contributors\|may not be used to endorse\|endorse or promote" "$f"; then echo "BSD-3-Clause"
  elif grep -q "Redistribution and use in source and binary forms" "$f"; then echo "BSD-2-Clause"
  elif grep -q "This is free and unencumbered software released into the public domain" "$f"; then echo "Unlicense"
  elif grep -q "Creative Commons" "$f" && grep -q "CC0" "$f"; then echo "CC0-1.0"
  else echo "UNKNOWN"
  fi
}

tab="$(printf '\t')"
: > "$work/files.tsv"             # module, version, id, hash, file
: > "$prefix.tsv"
while IFS="$tab" read -r mod ver dir; do
  found=0
  for f in "$dir"/LICENSE* "$dir"/LICENCE* "$dir"/COPYING* "$dir"/NOTICE* "$dir"/UNLICENSE* "$dir"/license* "$dir"/licence*; do
    [ -f "$f" ] || continue
    # LICENSE.docs is the licence of a project's documentation, not of the code that is linked in
    case "$f" in *.docs) continue ;; esac
    # LICENSE.md and LICENSE.txt are the same file under other names: they are all taken, the hash dedupes the identical ones
    found=1
    id="$(identify "$f")"
    case "$(basename "$f")" in NOTICE*|notice*) id="NOTICE" ;; esac
    hash="$(tr -d '\r' < "$f" | sha256sum | cut -d' ' -f1)"
    printf '%s\t%s\t%s\t%s\t%s\n' "$mod" "$ver" "$id" "$hash" "$f" >> "$work/files.tsv"
    printf '%s\t%s\t%s\t%s\n' "$mod" "$ver" "$id" "$(basename "$f")" >> "$prefix.tsv"
  done
  if [ "$found" = "0" ]; then printf '%s\t%s\tUNKNOWN\t(no licence file)\n' "$mod" "$ver" >> "$prefix.tsv"; fi
done < "$list"

{
  echo "Licence texts of the Go modules linked into the program (collected from the module sources by scripts/notices/collect-go-licenses.sh)."
  echo "Every distinct text appears once, followed by the modules it applies to. Modules: $(wc -l < "$list" | tr -d ' ')."
  echo
  cut -f4 "$work/files.tsv" | sort -u | while read -r hash; do
    mods="$(awk -F'\t' -v h="$hash" '$4==h {print $1"@"$2}' "$work/files.tsv" | sort -u | tr '\n' ' ')"
    id="$(awk -F'\t' -v h="$hash" '$4==h {print $3; exit}' "$work/files.tsv")"
    file="$(awk -F'\t' -v h="$hash" '$4==h {print $5; exit}' "$work/files.tsv")"
    echo "================================================================================"
    echo "Licence: $id"
    echo "Applies to: $mods"
    echo "================================================================================"
    tr -d '\r' < "$file"
    echo
  done
} > "$prefix.txt"
echo "modules: $(wc -l < "$list" | tr -d ' '), distinct texts: $(cut -f4 "$work/files.tsv" | sort -u | wc -l | tr -d ' ')" >&2
echo "by licence:" >&2
cut -f3 "$prefix.tsv" | sort | uniq -c | sort -rn >&2
