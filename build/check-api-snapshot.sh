#!/usr/bin/env bash
# Fails when the app API version this tree serves (AppApiContract.Version) has no published snapshot in blocwerk-contracts,
# at the commit build/api-contract/contracts.ref names. A full release runs it before anything is built or published
# (main.yml): what a release serves is what clients are built against. Pull requests, main and prereleases only get the
# warning of build/check-api-contract.sh.
#
# Usage: build/check-api-snapshot.sh
#   BLOCWERK_CONTRACTS_DIR  a blocwerk-contracts checkout to read instead of the published commit
set -euo pipefail

repo="$(cd "$(dirname "$0")/.." && pwd)"
ref_file=build/api-contract/contracts.ref

fail() {
  echo "::error title=API snapshot::$*" >&2
  exit 1
}

version="$(sed -n 's/.*const string Version = "\([0-9.]*\)";.*/\1/p' "$repo/src/Blocwerk.Web/AppApiContract.cs")"
[[ -n "$version" ]] || fail "no Version in src/Blocwerk.Web/AppApiContract.cs"
file="openapi/app-api/app-api-$version.json"

if [[ -n "${BLOCWERK_CONTRACTS_DIR:-}" ]]; then
  where="$BLOCWERK_CONTRACTS_DIR"
  status=404
  [[ ! -f "$where/$file" ]] || status=200
else
  ref="$(grep -v '^#' "$repo/$ref_file" | head -n 1)"
  [[ "$ref" =~ ^[0-9a-f]{40}$ ]] || fail "$ref_file: not a full commit SHA"
  where="blocwerk-contracts at $ref"
  status="$(curl -sSL --retry 3 -o /dev/null -w '%{http_code}' \
    "https://raw.githubusercontent.com/zannagh/blocwerk-contracts/$ref/$file")" || fail "$where could not be read"
fi

case "$status" in
  200) echo "App API $version is published: $file in $where" ;;
  404) fail "this release serves app API $version, which has no snapshot in $where. Nothing was built or published." \
    "Add $file to blocwerk-contracts (docs/openapi/blocwerk-v1.json of this commit), set $ref_file to the commit that" \
    "has it, and release again." ;;
  *) fail "$file in $where could not be read: HTTP $status" ;;
esac
