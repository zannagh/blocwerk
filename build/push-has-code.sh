#!/usr/bin/env bash
# Prints true when a push to a branch changes code, else false: the rule by which .github/workflows/main.yml
# decides whether a push builds and pushes an image. The diff against <since> (the commit's first
# parent without it) counts as code when it
# touches a workflow, Markdown under src/ (the app ships it and tests read it) or any file that is not Markdown, YAML
# or HTML. Both paths of a move count.
# Usage: build/push-has-code.sh <commit> [<since>]
set -euo pipefail

commit="$1"
since="${2:-$commit~1}"
docs_pattern='\.(md|yaml|yml|html)$'
# Assigned first, so a failing git diff fails the script instead of reading as "no code".
changed="$(git diff --name-only --no-renames "$since" "$commit")"

while IFS= read -r file; do
  if [[ -n "$file" && ( "$file" =~ ^\.github/workflows/ || "$file" =~ ^src/.*\.md$ || ! "$file" =~ $docs_pattern ) ]]; then
    echo true
    exit 0
  fi
done <<< "$changed"
echo false
