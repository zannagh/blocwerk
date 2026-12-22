#!/usr/bin/env bash
# Runs a command until it succeeds, at most five times, with 5, 10, 20 and 40 seconds between the tries. Ends with the
# last try's exit code. For registry calls: a registry may not find for some seconds what it has just accepted.
# Usage: build/retry.sh <command> [args...]
set -uo pipefail

if [ $# -eq 0 ]; then
  echo "usage: $0 <command> [args...]" >&2
  exit 64
fi

delays=(5 10 20 40)
tries=$((${#delays[@]} + 1))
for ((try = 1; ; try++)); do
  "$@" && exit 0
  status=$?
  if ((try == tries)); then
    echo "retry: failed $tries times, giving up (exit code $status)" >&2
    exit "$status"
  fi
  echo "retry: try $try of $tries failed (exit code $status), next in ${delays[try - 1]} s" >&2
  sleep "${delays[try - 1]}"
done
