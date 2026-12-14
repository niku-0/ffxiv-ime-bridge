#!/usr/bin/env bash
# Rewrites the commits on the current branch that its upstream does not have yet, so each
# author and committer date keeps its moment and is written as +0000, as .githooks/pre-push
# requires. Nothing else changes, and the script checks that before it moves the branch:
# every new commit has the old one's tree, message, names, moments and byte size, and its
# parents are the old parents' new commits. The tree at the tip is unchanged, so the checkout
# needs no update. The commits get new hashes.
set -euo pipefail

branch=$(git symbolic-ref --quiet --short HEAD) || {
  echo "Check out the branch to re-date first." >&2
  exit 1
}
upstream=$(git rev-parse --abbrev-ref --symbolic-full-name '@{upstream}' 2>/dev/null) || {
  echo "$branch has no upstream to compare with; set one with git branch --set-upstream-to." >&2
  exit 1
}
old_head=$(git rev-parse HEAD)
commits=$(git rev-list --reverse --topo-order HEAD --not "$upstream")
if [ -z "$commits" ]; then
  echo "$branch has no commits that $upstream lacks."
  exit 0
fi

map=$(mktemp -d)
trap 'rm -rf "$map"' EXIT
new_of() { if [ -f "$map/$1" ]; then cat "$map/$1"; else echo "$1"; fi; }
fields() { git log -1 --format='%T%n%an%n%ae%n%at%n%cn%n%ce%n%ct%n%B' "$1"; }
fail() {
  echo "$1; $branch is left at $old_head." >&2
  exit 1
}

for commit in $commits; do
  if git cat-file commit "$commit" | sed '/^$/q' | grep -q '^gpgsig'; then
    fail "$commit is signed, and a new date would break its signature"
  fi

  # Only header lines change, and only their offsets and parent hashes, which keep their length.
  new=$(git cat-file commit "$commit" | awk -v map="$map" '
    BEGIN { header = 1 }
    header && /^$/ { header = 0 }
    header && /^parent / { file = map "/" $2; if ((getline mapped < file) > 0) $0 = "parent " mapped; close(file) }
    header && /^(author|committer) / { sub(/[+-][0-9][0-9][0-9][0-9]$/, "+0000") }
    { print }
  ' | git hash-object -t commit -w --stdin)

  [ "$(git cat-file -s "$new")" = "$(git cat-file -s "$commit")" ] || fail "$commit changed size when re-dated"
  [ "$(fields "$new")" = "$(fields "$commit")" ] || fail "$commit changed more than its offsets when re-dated"
  expected=$(for parent in $(git rev-parse "$commit^@"); do new_of "$parent"; done)
  [ "$(git rev-parse "$new^@")" = "$expected" ] || fail "$commit lost its parents when re-dated"
  echo "$new" >"$map/$commit"
done

new_head=$(new_of "$old_head")
[ "$(git rev-parse "$new_head^{tree}")" = "$(git rev-parse "$old_head^{tree}")" ] || fail "the tip's tree changed"
if [ "$new_head" = "$old_head" ]; then
  echo "Every commit on $branch that $upstream lacks is already dated +0000."
  exit 0
fi
git update-ref -m "redate-utc: write dates as +0000" "refs/heads/$branch" "$new_head" "$old_head"

echo "Re-dated the commits on $branch that $upstream lacks; each keeps its moment, tree and message:"
for commit in $commits; do
  new=$(new_of "$commit")
  if [ "$new" = "$commit" ]; then state="unchanged"; else state="-> $(git rev-parse --short "$new")"; fi
  printf '  %s %-11s %s\n' "$(git rev-parse --short "$commit")" "$state" "$(git log -1 --format='%ai  %s' "$new")"
done
echo "The old tip was $old_head; git reset --keep $old_head goes back to it."

stale=$(for commit in $commits; do
  [ "$(new_of "$commit")" = "$commit" ] || git for-each-ref --format='%(refname:short)' --contains "$commit" refs/heads/
done | sort -u)
if [ -n "$stale" ]; then
  echo "These branches still hold the old commits; rebase them onto $branch with TZ=UTC set before landing them:"
  printf '  %s\n' $stale
fi
