#!/usr/bin/env bash
# Fails when docs/openapi/blocwerk-v1.json breaks a client built against a contract version the server still serves:
# it is compared with every snapshot in blocwerk-contracts (openapi/app-api/) from AppApiContract.OldestServed up.
# Files only, no running app. CI runs it after the step that proves the file matches the code (main.yml).
#
# A deliberate exception goes into build/api-contract/ignore.txt (oasdiff's --err-ignore format), reviewed like code.
# Usage: build/check-api-contract.sh
#   BLOCWERK_CONTRACTS_DIR  a blocwerk-contracts checkout to read instead of downloading build/api-contract/contracts.ref
#   OASDIFF                 an oasdiff binary to use instead of downloading the pinned one
set -euo pipefail

repo="$(cd "$(dirname "$0")/.." && pwd)"
config="$repo/build/api-contract"
current_spec="$repo/docs/openapi/blocwerk-v1.json"
contract_file="$repo/src/Blocwerk.Web/AppApiContract.cs"
work="$(mktemp -d)"

fail() {
  echo "::error::$*" >&2
  exit 1
}

constant() {
  sed -n "s/.*const string $1 = \"\([0-9.]*\)\";.*/\1/p" "$contract_file"
}

# Whether version $1 is at least version $2.
at_least() {
  [[ "$(printf '%s\n%s\n' "$2" "$1" | sort -t. -k1,1n -k2,2n -k3,3n | head -n 1)" == "$2" ]]
}

install_oasdiff() {
  local version=1.46.0 asset sum
  case "$(uname -s)-$(uname -m)" in
    Linux-x86_64) asset=linux_amd64 sum=f426537c8798109d096d2b72e63b02bfcc1de03f3b732c215032b872f76b39c9 ;;
    Linux-aarch64) asset=linux_arm64 sum=10b4eaab5e1f43021a9963b9087710b0603c430cb14b24c5897568cffce275a9 ;;
    Darwin-*) asset=darwin_all sum=a3e21a4d715f4b53ab2cef7cc5c8ec3da5916eefb60c318bf34a829ec0ab05ec ;;
    *) fail "no pinned oasdiff for $(uname -s)-$(uname -m): set OASDIFF" ;;
  esac
  curl -fsSL --retry 3 -o "$work/oasdiff.tar.gz" \
    "https://github.com/oasdiff/oasdiff/releases/download/v$version/oasdiff_${version}_$asset.tar.gz"
  echo "$sum  $work/oasdiff.tar.gz" | shasum -a 256 -c - >/dev/null || fail "oasdiff download: wrong checksum"
  tar -xzf "$work/oasdiff.tar.gz" -C "$work" oasdiff
  OASDIFF="$work/oasdiff"
}

fetch_contracts() {
  local ref
  ref="$(grep -v '^#' "$config/contracts.ref" | head -n 1)"
  curl -fsSL --retry 3 -o "$work/contracts.tar.gz" "https://codeload.github.com/zannagh/blocwerk-contracts/tar.gz/$ref"
  mkdir "$work/contracts"
  tar -xzf "$work/contracts.tar.gz" -C "$work/contracts" --strip-components=1
  BLOCWERK_CONTRACTS_DIR="$work/contracts"
}

version="$(constant Version)"
oldest="$(constant OldestServed)"
[[ -n "$version" && -n "$oldest" ]] || fail "no Version or OldestServed in $contract_file"
[[ -n "${OASDIFF:-}" ]] || install_oasdiff
[[ -n "${BLOCWERK_CONTRACTS_DIR:-}" ]] || fetch_contracts
snapshots="$BLOCWERK_CONTRACTS_DIR/openapi/app-api"
[[ -f "$snapshots/app-api-$oldest.json" ]] || fail "no snapshot of the oldest version served, app-api-$oldest.json"

failed=0
for base in "$snapshots"/app-api-*.json; do
  snapshot="${base##*/app-api-}"
  snapshot="${snapshot%.json}"
  at_least "$snapshot" "$oldest" || continue
  at_least "$version" "$snapshot" || fail "contract version $version is older than the published snapshot $snapshot"

  # A snapshot that declares no sign-in (1.0.0) would read every declared one as access taken away.
  revision="$current_spec"
  if [[ "$(jq '.components.securitySchemes // empty | length' "$base")" == "" ]]; then
    revision="$work/without-security.json"
    jq 'del(.paths[][].security?, .components.securitySchemes)' "$current_spec" >"$revision"
  fi

  # severity-levels.txt (it takes no comments) raises to errors what oasdiff lets pass: a removed optional response
  # field, a changed content type, and a removed request field or parameter (the server would ignore what is sent).
  echo "Comparing with $snapshot"
  "$OASDIFF" breaking "$base" "$revision" --fail-on ERR \
    --severity-levels "$config/severity-levels.txt" --err-ignore "$config/ignore.txt" || failed=1

  # A published version names one API: any change to it, additions included, needs a new number.
  if [[ "$snapshot" == "$version" ]]; then
    changes="$("$OASDIFF" changelog "$base" "$revision" -f json | jq 'length')"
    if [[ "$changes" != "0" ]]; then
      echo "::error::the description differs from the published $version ($changes changes): raise AppApiContract.Version" >&2
      failed=1
    fi
  fi
done

[[ "$failed" == 0 ]] || fail "the API description breaks a client the server still serves (docs/openapi/README.md)"
echo "No breaking change for clients from contract $oldest to $version."
