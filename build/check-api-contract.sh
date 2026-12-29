#!/usr/bin/env bash
# Fails when docs/openapi/blocwerk-v1.json breaks a client built against a contract version the server still serves.
# It is compared with
#   - every published snapshot in blocwerk-contracts (openapi/app-api/) from AppApiContract.OldestServed up, and
#   - the file as the base branch has it, which covers what is not published yet.
# Nothing older than OldestServed is compared. Files only, no running app. CI runs it after the step that proves the
# file matches the code (main.yml).
#
# A deliberate exception goes into build/api-contract/ignore.txt (oasdiff's --err-ignore format), reviewed like code.
# Usage: build/check-api-contract.sh
#   BLOCWERK_API_BASE       the commit holding the base branch's file (default HEAD^1: the base of CI's merge commit)
#   BLOCWERK_CONTRACTS_DIR  a blocwerk-contracts checkout to read instead of downloading build/api-contract/contracts.ref
#   OASDIFF                 an oasdiff binary to use instead of downloading the pinned one
set -euo pipefail

repo="$(cd "$(dirname "$0")/.." && pwd)"
config="$repo/build/api-contract"
spec=docs/openapi/blocwerk-v1.json
current_spec="$repo/$spec"
contract_file="$repo/src/Blocwerk.Web/AppApiContract.cs"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failed=0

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
  [[ "$ref" =~ ^[0-9a-f]{40}$ ]] || fail "build/api-contract/contracts.ref: not a full commit SHA"
  curl -fsSL --retry 3 -o "$work/contracts.tar.gz" "https://codeload.github.com/zannagh/blocwerk-contracts/tar.gz/$ref"
  mkdir "$work/contracts"
  tar -xzf "$work/contracts.tar.gz" -C "$work/contracts" --strip-components=1
  BLOCWERK_CONTRACTS_DIR="$work/contracts"
}

# Fails the run when the current file breaks what a client of $1 relies on. Sets $revision to what was compared.
breaking() {
  local base="$1"

  # A base that declares no sign-in (1.0.0) would read every declared one as access taken away.
  revision="$current_spec"
  if [[ "$(jq 'has("components") and (.components | has("securitySchemes"))' "$base")" != "true" ]]; then
    revision="$work/without-security.json"
    jq 'del(.paths[][].security?, .components.securitySchemes)' "$current_spec" >"$revision"
  fi

  "$OASDIFF" breaking "$base" "$revision" --fail-on ERR \
    --severity-levels "$config/severity-levels.txt" --err-ignore "$work/ignore.txt" || failed=1
}

version="$(constant Version)"
oldest="$(constant OldestServed)"
[[ -n "$version" && -n "$oldest" ]] || fail "no Version or OldestServed in $contract_file"
at_least "$version" "$oldest" || fail "OldestServed $oldest is newer than Version $version"
[[ -n "${OASDIFF:-}" ]] || install_oasdiff
[[ -n "${BLOCWERK_CONTRACTS_DIR:-}" ]] || fetch_contracts
snapshots="$BLOCWERK_CONTRACTS_DIR/openapi/app-api"

# oasdiff would honour a commented-out entry too.
grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$' "$config/ignore.txt" >"$work/ignore.txt" || true

# A version no server has released yet has no snapshot; any older one served must have one.
if [[ "$oldest" != "$version" && ! -f "$snapshots/app-api-$oldest.json" ]]; then
  fail "no snapshot of the oldest version served, app-api-$oldest.json"
fi

compared=()
for base in "$snapshots"/app-api-*.json; do
  [[ -f "$base" ]] || continue
  snapshot="${base##*/app-api-}"
  snapshot="${snapshot%.json}"
  at_least "$snapshot" "$oldest" || continue
  at_least "$version" "$snapshot" || fail "contract version $version is older than the published snapshot $snapshot"

  echo "Comparing with the published $snapshot"
  breaking "$base"
  compared+=("$snapshot")

  # A published version names one API: a changed route, parameter, field or sign-in needs a new number.
  if [[ "$snapshot" == "$version" ]]; then
    changes="$("$OASDIFF" changelog "$base" "$revision" -f json | jq 'length')"
    if [[ "$changes" != "0" ]]; then
      echo "::error::the description differs from the published $version ($changes changes): raise AppApiContract.Version" >&2
      failed=1
    fi
  fi
done

[[ -f "$snapshots/app-api-$version.json" ]] ||
  echo "::warning::contract $version is not published in blocwerk-contracts yet: only the base branch covers it"

base_ref="${BLOCWERK_API_BASE:-HEAD^1}"
git -C "$repo" show "$base_ref:$spec" >"$work/base.json" || fail "cannot read $spec at $base_ref"
base_version="$(jq -r '.info.version' "$work/base.json")"

# A base older than OldestServed is what a deliberate breaking change leaves behind.
if [[ "$base_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] && ! at_least "$base_version" "$oldest"; then
  echo "The base branch's $base_version is no longer served: not compared"
else
  echo "Comparing with the base branch ($base_version)"
  breaking "$work/base.json"
  compared+=("base branch $base_version")
fi

[[ "$failed" == 0 ]] || fail "the API description breaks a client the server still serves (docs/openapi/README.md)"
if [[ ${#compared[@]} -eq 0 ]]; then
  echo "Nothing compared: no served version older than $version exists."
else
  echo "No breaking change in $version compared with: $(printf '%s; ' "${compared[@]}")nothing older than $oldest."
fi
