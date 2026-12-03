#!/usr/bin/env bash
#
# Re-checks every Microsoft Learn URL in the Help reference catalogue.
#
# Reports HTTP failures and links that now resolve somewhere other than the requested path, so the
# lastVerified / lastReviewed dates can be refreshed with evidence. It is a maintainer tool: the
# product and its test suite never make a network call, and CI does not depend on it.
#
# Usage:
#   bash scripts/Test-LearnReferences.sh [path/to/learn-references.json]
#
# Exit codes: 0 every URL returned 200; 1 at least one failure; 2 usage, missing file or no curl.

set -u

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
catalogue="${1:-$root/src/PurviewCopilot.Application/Guidance/learn-references.json}"

if [ ! -f "$catalogue" ]; then
    echo "Catalogue not found: $catalogue" >&2
    exit 2
fi

if ! command -v curl >/dev/null 2>&1; then
    echo "curl is required to check the catalogue URLs." >&2
    exit 2
fi

urls="$(sed -n 's/^[[:space:]]*"url":[[:space:]]*"\([^"]*\)".*/\1/p' "$catalogue")"
if [ -z "$urls" ]; then
    echo "No URLs found in $catalogue" >&2
    exit 2
fi

total=0
ok=0
redirects=0
moved=0
failures=0

while IFS= read -r url; do
    [ -z "$url" ] && continue
    total=$((total + 1))

    if ! response="$(curl -sS -o /dev/null -L --max-time 30 -w '%{http_code}|%{url_effective}' "$url" 2>/dev/null)"; then
        failures=$((failures + 1))
        echo "FAIL  curl error            $url"
        continue
    fi

    code="${response%%|*}"
    effective="${response#*|}"

    if [ "$code" != "200" ]; then
        failures=$((failures + 1))
        echo "FAIL  HTTP $code              $url"
        continue
    fi

    ok=$((ok + 1))

    # Learn serves a locale-neutral path by redirecting to /<locale>/<path>. That is expected; a
    # different path or a query change is worth reporting before the date is refreshed.
    requested_path="${url#https://learn.microsoft.com}"
    requested_path="${requested_path%%\?*}"
    effective_path="${effective#https://learn.microsoft.com}"
    effective_path="${effective_path%%\?*}"
    effective_path="$(printf '%s' "$effective_path" | sed -E 's#^/[a-z]{2}(-[a-z]{2,4})?/#/#')"

    if [ "$effective_path" != "$requested_path" ]; then
        moved=$((moved + 1))
        echo "MOVED $url -> $effective"
    elif [ "$effective" != "$url" ]; then
        redirects=$((redirects + 1))
    fi
done <<< "$urls"

echo
echo "Checked $total URL(s) on $(date -u +%Y-%m-%d): $ok returned HTTP 200, $redirects locale redirect(s), $moved moved, $failures failure(s)."

if [ "$failures" -ne 0 ]; then
    echo "Refresh lastVerified only after every failure is fixed." >&2
    exit 1
fi

echo "If this is a real re-check, update lastVerified and lastReviewed in the catalogue to $(date -u +%Y-%m-%d)."
