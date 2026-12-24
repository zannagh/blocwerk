#!/usr/bin/env bash
# Tests build/retry.sh with a fake helm that fails the first FAILURES times, and a fake sleep that only notes the pause.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

cat > "$tmp/helm" <<'FAKE'
#!/usr/bin/env bash
echo "$*" >> "$LOG/calls"
count=$(wc -l < "$LOG/calls")
if ((count <= FAILURES)); then
  echo "Error: failed to perform \"Tag\" on destination: not found (${count// /})" >&2
  exit $((10 + count))
fi
echo "Pushed"
FAKE
cat > "$tmp/sleep" <<'FAKE'
#!/usr/bin/env bash
echo "$1" >> "$LOG/pauses"
FAKE
chmod +x "$tmp/helm" "$tmp/sleep"

fail() {
  echo "FAIL $1" >&2
  exit 1
}

# check <name> <failures> <expected exit code> <expected calls> <expected pauses>
check() {
  local log="$tmp/$1" status=0 calls pauses
  mkdir "$log"
  touch "$log/calls" "$log/pauses"
  LOG="$log" FAILURES="$2" PATH="$tmp:$PATH" \
    "$here/retry.sh" helm push "dist/a chart.tgz" oci://example/charts > "$log/out" 2> "$log/err" || status=$?
  calls=$(grep -cxF 'push dist/a chart.tgz oci://example/charts' "$log/calls" || true)
  pauses=$(paste -sd ' ' "$log/pauses")
  if [ "$status/$calls/$pauses" != "$3/$4/$5" ]; then
    cat "$log/err" >&2
    fail "$1: exit code/calls/pauses $status/$calls/$pauses, expected $3/$4/$5"
  fi
  echo "ok $1"
}

check first-try 0 0 1 ""
check fails-twice 2 0 3 "5 10"
check last-try 4 0 5 "5 10 20 40"
check always-fails 99 15 5 "5 10 20 40"
grep -qF 'not found (5)' "$tmp/always-fails/err" || fail "the last error is not shown"
[ "$(cat "$tmp/fails-twice/out")" = "Pushed" ] || fail "the output is not only the command's own"
echo "all passed"
