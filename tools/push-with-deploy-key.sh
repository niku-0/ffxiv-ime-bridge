#!/usr/bin/env bash
set -euo pipefail

readonly repo_url='git@github.com:niku-0/ffxiv-ime-bridge.git'
# GitHub's published ED25519 host key (SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU).
# Pinned, not learned on first use: a key offered later is refused, never trusted silently.
readonly host_key='github.com ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl'

die() {
  echo "push-with-deploy-key: $*" >&2
  exit 2
}

[ -n "${DEPLOY_KEY:-}" ] || die "DEPLOY_KEY is not set; run this through infinitary-secrets-axi inject"

mode=${1:-}
[ $# -gt 0 ] && shift
dry_run=()
refspec=
case $mode in
  ls-remote)
    [ $# -eq 0 ] || die "ls-remote takes no arguments"
    ;;
  push)
    if [ "${1:-}" = --dry-run ]; then
      dry_run=(--dry-run)
      shift
    fi
    [ $# -eq 1 ] || die "push takes one refspec, after an optional --dry-run"
    refspec=$1
    case $refspec in
      ''|+*|-*|:*) die "refusing refspec '$refspec': only a plain refspec, never a forced or deleting one" ;;
    esac
    destination=${refspec##*:}
    case $destination in
      ''|main|refs/heads/main) die "refusing to push to the default branch from this script" ;;
    esac
    ;;
  *)
    die "usage: ls-remote | push [--dry-run] <refspec>"
    ;;
esac

work=$(mktemp -d "${TMPDIR:-/tmp}/deploy-key-push.XXXXXXXX")
child=
on_signal() {
  [ -n "$child" ] && kill -TERM -- "-$child" 2>/dev/null || true
  exit 130
}
trap 'rm -rf "$work"' EXIT
trap on_signal INT TERM HUP

(umask 077 && printf '%s\n' "$DEPLOY_KEY" > "$work/key")
printf '%s\n' "$host_key" > "$work/known_hosts"
unset DEPLOY_KEY

# The captain's SSH agent, ssh config and git config are never read: the key
# is the only identity offered, and host keys come only from the pinned file.
unset SSH_AUTH_SOCK
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
export GIT_SSH_COMMAND="ssh -F /dev/null -i $work/key -o IdentitiesOnly=yes -o IdentityAgent=none -o BatchMode=yes -o StrictHostKeyChecking=yes -o UserKnownHostsFile=$work/known_hosts -o GlobalKnownHostsFile=/dev/null"

set -m
if [ "$mode" = ls-remote ]; then
  git ls-remote "$repo_url" &
else
  git push ${dry_run[@]+"${dry_run[@]}"} "$repo_url" "$refspec" &
fi
child=$!
set +m
rc=0
wait "$child" || rc=$?
exit "$rc"
