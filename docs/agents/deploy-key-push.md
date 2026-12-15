# Pushing with the agents' deploy key

Agents push this repository with a deploy key of its own, not with a person's SSH key.
The key is a write-enabled deploy key on `niku-0/ffxiv-ime-bridge` only, its private
half is kept in Infinitary's Secrets, and `tools/push-with-deploy-key.sh` is the only
thing that uses it.

## What the script does

- Takes the private key from the environment variable `DEPLOY_KEY`, which Secrets fills
  for one approved run. The key is written to a `0600` file in a folder made for this run
  and removed when the script exits, fails or is interrupted with INT, TERM or HUP.
- Offers only that key to GitHub. The person's SSH agent, SSH config and global Git
  config are not read.
- Checks GitHub's host key against the ED25519 key pinned in the script, whose
  fingerprint is the one GitHub publishes. A different key is refused; nothing is learned
  on first use.
- Pushes only to `git@github.com:niku-0/ffxiv-ime-bridge.git`, and only to one branch other
  than `main` or to one tag. It refuses any refspec that forces (`+`), deletes (`:`) or
  starts with an option, and it accepts no other flag than `--dry-run`.
- Takes a refspec in two forms. `<source>:<destination>` needs the destination in full, as
  `refs/heads/<branch>` or `refs/tags/<tag>`; a short one such as `side` or `heads/side` is
  refused, because Git decides what it means from the refs on GitHub. A source alone, such
  as `side`, `v1.2.3` or `HEAD`, is resolved to the local branch or tag it names and pushed
  to the same full name, so `HEAD` with `main` checked out is refused.
- Has two modes: `ls-remote` reads the repository's refs, and `push [--dry-run] <refspec>`
  pushes one ref.

## How an agent runs it

Use Secrets' `inject`, which asks the person to approve each run:

```sh
infinitary-secrets-axi inject --env '{"DEPLOY_KEY":"<reference>"}' --reason '<why>' --id <id> -- bash tools/push-with-deploy-key.sh push <refspec>
```

`<reference>` is the reference Secrets gave when the key was kept. Read the refs first with
`... -- bash tools/push-with-deploy-key.sh ls-remote`. Run `--dry-run` before a real push.

Each approval is the person's own confirmation. Secrets can ask for one run only, or for
the rest of the task; it cannot restrict the key to the agent alone. Anything running as
the same user while the keyring is unlocked can read the stored key.

## Setup and rotation

1. Make a key pair in a private folder: `ssh-keygen -t ed25519 -N '' -C '<label>' -f <folder>/key`.
2. Add `key.pub` on GitHub as a deploy key titled for this repository, with write access.
3. Keep `key` in Secrets under the name `ffxiv-deploy-key`, place `niku-0/ffxiv-ime-bridge`.
   Delete the local files once Secrets holds the key.
4. To rotate, repeat the steps with a new key, replace the kept secret, and delete the old
   deploy key on GitHub.
5. To revoke, delete the deploy key on GitHub. This stops every push at once, whatever
   Secrets still holds.

If GitHub's published ED25519 host key ever changes, update the `host_key` line in the
script from the fingerprint GitHub publishes, and check it with `ssh-keygen -lf`.
