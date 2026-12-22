#!/usr/bin/env bash
# Runs the tests marked [Trait("Needs", "ffmpeg")] inside an image that has the app's own ffmpeg (docker/Dockerfile, target
# runtime-base). Those tests skip themselves where ffmpeg is missing, so a run counts only when every one of them passed: a
# skipped test, or none found at all, fails this script.
# The repository is mounted under its own path, where the built tests look for it, and .NET comes from outside, as the
# image has no SDK.
# Usage: build/run-video-tests.sh <image> <folder of a Linux .NET SDK> [configuration, default Release]
set -euo pipefail

image="$1"
sdk="$(cd "$2" && pwd)"
configuration="${3:-Release}"
repo="$(cd "$(dirname "$0")/.." && pwd)"
tests="test/Blocwerk.Core.Tests/bin/$configuration/net10.0/Blocwerk.Core.Tests.dll"
results="$(mktemp -d)"

if [[ ! -f "$repo/$tests" ]]; then
  echo "$tests is missing: build test/Blocwerk.Core.Tests first" >&2
  exit 1
fi

docker run --rm "$image" ffmpeg -version | head -1

status=0
docker run --rm --user "$(id -u):$(id -g)" \
  -v "$repo:$repo" -v "$sdk:/sdk:ro" -v "$results:/results" -w "$repo" \
  -e HOME=/tmp -e DOTNET_ROOT=/sdk -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 \
  "$image" /sdk/dotnet test "$tests" --filter "Needs=ffmpeg" \
  --logger "trx;LogFileName=video.trx" --results-directory /results || status=$?

if [[ ! -f "$results/video.trx" ]]; then
  echo "::error::the video tests left no result (dotnet test: exit code $status)"
  exit 1
fi

# One UnitTestResult per test case; a skipped one has the outcome NotExecuted.
outcomes="$(grep -oE '<UnitTestResult [^>]*>' "$results/video.trx" || true)"
all="$(grep -c 'outcome=' <<< "$outcomes" || true)"
passed="$(grep -c 'outcome="Passed"' <<< "$outcomes" || true)"
echo "video tests: $passed of $all passed"

if [[ "$all" -eq 0 ]]; then
  echo "::error::no test is marked Needs=ffmpeg"
  exit 1
fi

if [[ "$passed" -ne "$all" ]]; then
  grep -v 'outcome="Passed"' <<< "$outcomes" | sed -E 's/.* testName="([^"]*)".*/not passed: \1/'
  echo "::error::$((all - passed)) of $all video tests were skipped or failed"
  exit 1
fi

exit "$status"
