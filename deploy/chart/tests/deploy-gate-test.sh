#!/usr/bin/env bash
# Dry-run harness for files/deploy-gate.sh: runs the real script against a fake curl, sleep and gate-lib in a throwaway
# directory and checks which app calls it made. Nothing touches the network or a cluster.
# Run: bash deploy/chart/tests/deploy-gate-test.sh
set -euo pipefail

HERE=$(cd "$(dirname "$0")" && pwd)
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/bin"

# The script sources /gate/gate-lib.sh; point it at a fake that reports one ready web pod on an older rollout.
sed "s#/gate/gate-lib.sh#$WORK/gate-lib.sh#" "$HERE/../files/deploy-gate.sh" > "$WORK/deploy-gate.sh"
cat > "$WORK/gate-lib.sh" <<'FAKE'
pods_json() { echo '{}'; }
running_rollouts() { echo old; }
pod_readiness() { echo ready; }
FAKE

# The fake curl: /health/ready-to-deploy answers the next line of $GATE_DIR/ready (the last line repeats); every POST
# is appended to $GATE_DIR/calls; update-soon fails when $GATE_DIR/soon_fails exists; /health/busy-eta answers
# $GATE_DIR/eta (default 0).
cat > "$WORK/bin/curl" <<'FAKE'
#!/usr/bin/env bash
url="${*: -1}"
case "$url" in
  */health/ready-to-deploy)
    n=$(cat "$GATE_DIR/polls" 2>/dev/null || echo 0); n=$((n + 1)); echo "$n" > "$GATE_DIR/polls"
    line=$(sed -n "${n}p" "$GATE_DIR/ready"); [ -n "$line" ] || line=$(tail -n 1 "$GATE_DIR/ready")
    printf '%s' "$line" ;;
  */health/busy-eta) cat "$GATE_DIR/eta" 2>/dev/null || printf '0' ;;
  */api/v1/maintenance/update-soon) echo update-soon >> "$GATE_DIR/calls"; [ -e "$GATE_DIR/soon_fails" ] && exit 22; exit 0 ;;
  */api/v1/maintenance/announce) echo announce >> "$GATE_DIR/calls"; exit 0 ;;
  */api/v1/maintenance/flush-edits) echo flush >> "$GATE_DIR/calls"; printf '{}\n200' ;;
  *) exit 7 ;;
esac
FAKE
printf '#!/bin/sh\nexit 0\n' > "$WORK/bin/sleep"
chmod +x "$WORK/bin/curl" "$WORK/bin/sleep"

failures=0
scenario() {
  local name=$1 ready=$2 expect=$3 says=${4:-}
  local dir=$WORK/$name
  mkdir -p "$dir"
  printf '%b\n' "$ready" > "$dir/ready"
  [ -z "${SOON_FAILS:-}" ] || touch "$dir/soon_fails"
  [ -z "${ETA:-}" ] || printf '%s' "$ETA" > "$dir/eta"
  : > "$dir/calls"
  local log
  log=$(GATE_DIR=$dir PATH="$WORK/bin:$PATH" RELEASE=blocwerk PORT=5050 TARGET=new TARGET_IMAGE=img MAX_DEFER=3 \
    ETA_MAX_DEFER=5 POLL_SECONDS=1 ANNOUNCE_ETA=600 ANNOUNCE_GRACE=0 FLUSH_TIMEOUT=5 BLOCWERK_DEPLOY_API_KEY=bwk_test \
    sh "$WORK/deploy-gate.sh" 2>&1 || true)
  local got
  got="calls=[$(tr '\n' ' ' < "$dir/calls" | sed 's/ $//')]"
  if [ "$got" = "$expect" ] && { [ -z "$says" ] || grep -qF "$says" <<< "$log"; }; then
    echo "ok   $name"
  else
    echo "FAIL $name: expected '$expect'${says:+ saying \"$says\"}, got '$got'"
    while IFS= read -r line; do echo "     | $line"; done <<< "$log"
    failures=$((failures + 1))
  fi
}

# name                      ready (one poll per line)   expected app calls
scenario idle-deploys         'idle'                     "calls=[announce flush]"
scenario busy-then-idle       'busy\nbusy\nidle'         "calls=[update-soon update-soon announce flush]"
SOON_FAILS=1 scenario soon-fails-still-waits 'busy\nbusy\nidle' "calls=[update-soon update-soon announce flush]" "update-soon notice failed; waiting anyway"
scenario busy-cap-deploys     'busy'                     "calls=[update-soon update-soon update-soon update-soon announce flush]" "deploying anyway (cap)"
# A reported end keeps the wait going past the busy budget (MAX_DEFER 3), up to ETA_MAX_DEFER (5) polls in all.
ETA=600 scenario eta-defers-then-idle 'busy\nbusy\nbusy\nbusy\nidle' "calls=[update-soon update-soon update-soon update-soon announce flush]" "app busy for about 10 more min, deferring (4/5)"
ETA=600 scenario eta-cap-deploys 'busy' "calls=[update-soon update-soon update-soon update-soon update-soon update-soon announce flush]" "still busy after 5 polls; deploying anyway (cap)"

if [ "$failures" -ne 0 ]; then
  echo "$failures scenario(s) failed"
  exit 1
fi
echo "all scenarios passed"
