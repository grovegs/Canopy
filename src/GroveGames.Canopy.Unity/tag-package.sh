#!/usr/bin/env bash
# Tags the Unity package alone, with its version written into package.json, as upm/v1.2.3. Unity shows that version and not the tag's. Usage: VERSION=1.2.3 tag-package.sh
set -euo pipefail

: "${VERSION:?}"
cd "$(git -C "$(dirname "${BASH_SOURCE[0]}")" rev-parse --show-toplevel)"
package=src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# An index of its own, so the checkout stays as it is and main needs no commit for a release.
export GIT_AUTHOR_NAME="github-actions[bot]" GIT_AUTHOR_EMAIL="github-actions[bot]@users.noreply.github.com"
export GIT_COMMITTER_NAME="$GIT_AUTHOR_NAME" GIT_COMMITTER_EMAIL="$GIT_AUTHOR_EMAIL"
export GIT_INDEX_FILE="$work/index"
git read-tree HEAD
git show "HEAD:$package/package.json" | sed -E "s/^(  \"version\": )\"[^\"]*\"/\1\"$VERSION\"/" > "$work/package.json"
grep -q "^  \"version\": \"$VERSION\"" "$work/package.json"
git update-index --cacheinfo "100644,$(git hash-object -w "$work/package.json"),$package/package.json"
commit="$(git commit-tree "$(git write-tree --prefix="$package/")" -m "Canopy $VERSION for Unity" -m "From $(git rev-parse HEAD)")"
git tag "upm/v$VERSION" "$commit"
echo "upm/v$VERSION"
