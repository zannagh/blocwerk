#!/usr/bin/env bash
# Prints the commit of the last push to main for which the given workflow ran through green. A newer push cancels the run
# before it, so a run must look at everything since then and not at its own commit alone: otherwise a push of docs would
# cancel the build of the code pushed just before it, and nothing would ever build that code.
# Prints git's empty tree when there is no such commit or it cannot be read: then everything counts as changed.
# Usage: build/last-green-push.sh <workflow file>    (in GitHub Actions, with GH_TOKEN)
set -euo pipefail

empty_tree=4b825dc642cb6eb9a060e54bf8d69288fbee4904
sha="$(gh api "repos/$GITHUB_REPOSITORY/actions/workflows/$1/runs?branch=main&event=push&status=success&per_page=1" --jq '.workflow_runs[0].head_sha // empty' || true)"
if [[ "$sha" =~ ^[0-9a-f]{40}$ ]] && git merge-base --is-ancestor "$sha" HEAD 2>/dev/null; then
  echo "$sha"
else
  echo "$empty_tree"
fi
