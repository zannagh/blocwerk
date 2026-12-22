#!/usr/bin/env bash
# Prints true when a pull request changes code, else false: the rule by which .github/workflows/main.yml decides
# whether a pull request builds and tests. A PR is checked out as its merge commit, whose first parent is the base
# branch, so the commit's diff against that parent is the PR's change. Code is everything but Markdown, docs/ (except
# the generated OpenAPI file, which a test compares with the code) and deploy/chart/. Markdown under src/ is code: the
# app ships it and tests read it (the community rules). Both paths of a move count.
# Usage: build/pr-has-code.sh <merge commit>
set -euo pipefail

commit="$1"
# Assigned first, so a failing git diff fails the script instead of reading as "no code".
# --no-renames lists both paths of a move, so moving code into docs/ still counts as a code change.
changed="$(git diff --name-only --no-renames "$commit^1" "$commit")"

while IFS= read -r file; do
  if [[ -z "$file" || "$file" =~ ^deploy/chart/ ]]; then
    continue
  fi
  if [[ "$file" =~ \.md$ && ! "$file" =~ ^src/ ]]; then
    continue
  fi
  if [[ "$file" =~ ^docs/ && ! "$file" =~ ^docs/openapi/ ]]; then
    continue
  fi
  echo true
  exit 0
done <<< "$changed"
echo false
