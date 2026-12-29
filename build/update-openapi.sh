#!/usr/bin/env bash
# Regenerates docs/openapi/blocwerk-v1.json, the OpenAPI description of the API clients call
# (the routes an API key may call and the app's other routes, see OpenApiDescription.cs), from the app itself: builds
# Blocwerk.Web, starts it, and saves what it serves at /openapi/v1.json (keys sorted, so the file diffs cleanly).
#
# The app migrates its database on startup, so it needs a PostgreSQL it may create a database in:
#   BLOCWERK_OPENAPI_PG_HOST, _PORT, _USER, _PASSWORD (defaults localhost, 5432, postgres, empty).
# The database is blocwerk_openapi; nothing is written to it beyond the migrations.
# Public walls are switched on so that their routes, mapped only then, are described.
# CI runs this in the Postgres job and fails when the checked-in file differs (.github/workflows/main.yml).
set -euo pipefail

repo="$(cd "$(dirname "$0")/.." && pwd)"
out="$repo/docs/openapi/blocwerk-v1.json"
port="${BLOCWERK_OPENAPI_PORT:-5197}"
run_dir="$(mktemp -d)"

dotnet build "$repo/src/Blocwerk.Web" -c Debug --nologo -v q -nodeReuse:false -p:UseSharedCompilation=false
web_dir="$repo/src/Blocwerk.Web/bin/Debug/net10.0"

# Only what the runtime needs, so no Blocwerk variable of the developer's shell changes what is described.
env -i PATH="$PATH" HOME="$run_dir" DOTNET_ROOT="${DOTNET_ROOT:-}" DOTNET_NOLOGO=1 \
  ASPNETCORE_ENVIRONMENT=Development \
  ASPNETCORE_URLS="http://127.0.0.1:$port" \
  Blocwerk__Server__Url="http://127.0.0.1:$port" \
  Blocwerk__Postgres__Host="${BLOCWERK_OPENAPI_PG_HOST:-localhost}" \
  Blocwerk__Postgres__Port="${BLOCWERK_OPENAPI_PG_PORT:-5432}" \
  Blocwerk__Postgres__Username="${BLOCWERK_OPENAPI_PG_USER:-postgres}" \
  Blocwerk__Postgres__Password="${BLOCWERK_OPENAPI_PG_PASSWORD:-}" \
  Blocwerk__Postgres__Database=blocwerk_openapi \
  Blocwerk__WallImage__StoragePath="$run_dir/images" \
  Blocwerk__BetaVideo__StoragePath="$run_dir/videos" \
  Blocwerk__GitHubOAuth__Enabled=false \
  Blocwerk__PublicWalls__Enabled=true \
  Blocwerk__PublicWalls__AllowUntrustedProxy=true \
  dotnet "$web_dir/Blocwerk.Web.dll" >"$run_dir/app.log" 2>&1 &
app_pid=$!
trap 'kill "$app_pid" 2>/dev/null || true' EXIT

for _ in $(seq 1 600); do
  if curl -fsS "http://127.0.0.1:$port/openapi/v1.json" -o "$run_dir/v1.json" 2>/dev/null; then
    break
  fi
  if ! kill -0 "$app_pid" 2>/dev/null; then
    echo "The app exited before it served the document:" >&2
    tail -n 50 "$run_dir/app.log" >&2
    exit 1
  fi
  sleep 1
done

if [ ! -s "$run_dir/v1.json" ]; then
  echo "No document at /openapi/v1.json after 600 s:" >&2
  tail -n 50 "$run_dir/app.log" >&2
  exit 1
fi

# The gate is registered in the real pipeline, ahead of authentication: a too old client with a bad key is told to
# update, not that it is signed out.
status="$(curl -sS -o /dev/null -D "$run_dir/gate.headers" -w '%{http_code}' \
  -H 'Authorization: Bearer not-a-key' -H 'X-Blocwerk-Client: ios/0.1.0 (contract 0.9.0)' \
  "http://127.0.0.1:$port/api/v1/me/walls")"
if [ "$status" != 426 ] || ! grep -qi '^x-blocwerk-contract:' "$run_dir/gate.headers" \
  || ! grep -qi '^x-blocwerk-contract-oldest:' "$run_dir/gate.headers"; then
  echo "A client older than the served contract got $status, not 426 with the version headers." >&2
  exit 1
fi

mkdir -p "$(dirname "$out")"
jq -S . "$run_dir/v1.json" >"$out"
echo "Wrote $out"
