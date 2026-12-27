#!/bin/bash
# Builds the image locally and saves it as docker/blocwerk.tar.gz, as the image job of main.yml builds it:
#   GITHUB_TOKEN=<token that may read packages> docker/build.sh
# The restore reads GitHub Packages, which needs a token even to read: it goes in as a BuildKit secret, never as a build
# argument. The version is GitVersion's for this checkout, the same two values the build job hands to the image job.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PROJECT_ROOT="$(dirname "$SCRIPT_DIR")"
IMAGE="ghcr.io/zannagh/blocwerk:latest"

if [ -z "${GITHUB_TOKEN:-}" ]; then
  echo "GITHUB_TOKEN is not set: the restore needs a token that may read the GitHub Packages feed." >&2
  exit 1
fi

cd "$PROJECT_ROOT"
dotnet tool restore >/dev/null
VERSION="$(dotnet gitversion -showvariable InformationalVersion)"
ASSEMBLY_VERSION="$(dotnet gitversion -showvariable AssemblySemVer)"

echo "Building blocwerk Docker image $VERSION ($ASSEMBLY_VERSION)..."
docker buildx build --load -t "$IMAGE" -f "$SCRIPT_DIR/Dockerfile" \
  --secret id=github_token,env=GITHUB_TOKEN \
  --build-arg VERSION="$VERSION" \
  --build-arg ASSEMBLY_VERSION="$ASSEMBLY_VERSION" \
  "$PROJECT_ROOT"

echo "Saving image to tarball..."
docker save "$IMAGE" | gzip > "$SCRIPT_DIR/blocwerk.tar.gz"

echo "Done: docker/blocwerk.tar.gz ($(du -h "$SCRIPT_DIR/blocwerk.tar.gz" | cut -f1))"
