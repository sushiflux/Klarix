#!/bin/sh
# Privacy check of the staged change (called by pre-commit). Fails the commit when
#   - a file below intern/ is staged (the folder is private and git-ignored), or
#   - an ADDED line carries details of the developer's machine or private contact data: Windows user paths, drive paths of the
#     developer's project folder, editor and tool folders, AppData paths or e-mail addresses at private mail providers.
# Single private IPv4 addresses (CIDR networks such as 172.16.0.0/12 are generic and not reported) only produce a warning, because tests
# legitimately use example addresses; the person committing checks that none is a real home-network host.
# The check script and its test contain the patterns on purpose. .gitignore and .dockerignore name the ignored tool folders on purpose and are not scanned.
# THIRD-PARTY-NOTICES.md, lock files and licence texts in a licenses/ folder quote third-party authors and are skipped for the e-mail
# pattern only.
# Bypass for a justified case: git commit --no-verify (then say why in the commit).
set -u

fail=0

staged_intern=$(git diff --cached --name-only --diff-filter=ACMR | grep -E '^intern/' || true)
if [ -n "$staged_intern" ]; then
    echo "Datenschutz-Pruefung: Dateien aus intern/ sind vorgemerkt (sie gehoeren nie in das Repository):" >&2
    echo "$staged_intern" | sed 's/^/  /' >&2
    fail=1
fi

# Added lines of the staged diff with file name and new line number: "<file>:<line>:<text>"
added=$(git diff --cached --unified=0 --no-color --diff-filter=ACMR -- . ':(exclude)version.txt' ':(exclude)scripts/git-hooks/privacy-check.sh' ':(exclude)scripts/git-hooks/hooks.test.mjs' ':(exclude).gitignore' ':(exclude).dockerignore' | awk '
    /^\+\+\+ b\// { file = substr($0, 7); next }
    /^@@ / { match($0, /\+[0-9]+/); line = substr($0, RSTART + 1, RLENGTH - 1) + 0; next }
    /^\+/ { print file ":" line ":" substr($0, 2); line++ }
')

# Windows paths are case-insensitive, so the drive form also matches "c:\users\..."; the drive-less form stays case-sensitive because
# lower-case "users/" is common in URLs and API routes.
path_pattern='((?i:[A-Za-z]:[\\/]+Users[\\/])|Users[\\/]+(?![<{%$*]|user\b|username\b|name\b|you\b|your|example|Public\b|Default\b|Shared\b|\.\.\.)[A-Za-z0-9_.-]|[A-Za-z]:[\\/]+Projekte|\.claude[\\/]|\.gemini|AppData[\\/]+(Local|Roaming))'
ip_pattern='\b(192\.168|10\.[0-9]{1,3}|172\.(1[6-9]|2[0-9]|3[01]))\.[0-9]{1,3}\.[0-9]{1,3}\b(?!/[0-9])'
mail_pattern='[A-Za-z0-9._%+-]+@(gmail|googlemail|outlook|hotmail|live|gmx|web|t-online|icloud|yahoo)\.[a-z.]+'

hits=$(printf '%s\n' "$added" | grep -P "$path_pattern" || true)
ip_hits=$(printf '%s\n' "$added" | grep -P "$ip_pattern" || true)
mail_hits=$(printf '%s\n' "$added" | grep -vE '^(THIRD-PARTY-NOTICES\.md|[^:]*package-lock\.json|[^:]*\.lock|([^:]*/)?licenses/[^:]*):' | grep -P "$mail_pattern" || true)
all_hits=$(printf '%s\n%s\n' "$hits" "$mail_hits" | sed '/^$/d')
if [ -n "$all_hits" ]; then
    echo "Datenschutz-Pruefung: private Pfade, Adressen oder Mail-Adressen in hinzugefuegten Zeilen (Datei:Zeile:Text):" >&2
    echo "$all_hits" | cut -c1-200 | sed 's/^/  /' >&2
    fail=1
fi

if [ -n "$ip_hits" ]; then
    echo "Datenschutz-Pruefung, Warnung (blockiert nicht): einzelne private IP-Adressen in hinzugefuegten Zeilen, bitte pruefen ob es Beispielwerte sind (Datei:Zeile:Text):" >&2
    echo "$ip_hits" | cut -c1-200 | sed 's/^/  /' >&2
fi

if [ "$fail" -ne 0 ]; then
    echo "Commit abgebrochen. Bereinigen und erneut versuchen (nur in begruendeten Ausnahmefaellen: git commit --no-verify)." >&2
    exit 1
fi
exit 0
