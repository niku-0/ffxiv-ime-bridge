## Agent skills

### Issue tracker

Issues live as GitHub issues on the public repo; every body and comment is drafted locally and posted only after review. Pre-switch tickets are archived under `.scratch/`. See `docs/agents/issue-tracker.md`.

### Triage labels

The five canonical triage roles use their default names as GitHub labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `CONTEXT.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.

### Releases

Releasing a version or writing its changelog: see `docs/agents/release.md`.

### Code review

`/code-review`'s Standards and Spec sub-agents are spawned as
`subagent_type: code-reviewer` (`.claude/agents/code-reviewer.md`:
Opus 5.5, medium effort).

### Build-enforced rules

The build fails on three rules; the severities are in `.editorconfig` and `BannedSymbols.txt`:

- **Never send chat (ADR-0001).** `BannedSymbols.txt` bans `UIModule.ProcessChatBoxEntry` and `ShellCommandModule.ExecuteCommandInner`. Write into the native input; never call a send path.
- **The Fcitx library awaits with `ConfigureAwait(false)` (ADR-0002).** CA2007 is an error in `src/FfxivImeBridge.Fcitx` only, not in the tests or the plugin.
- **A switch over an enum names every member.** IDE0010 and IDE0072 are errors. A switch statement also needs a `default`. A `default` does not stand in for a member: a new member fails each switch that does not name it. No ADR; the rule is in `Directory.Build.props` and `.editorconfig`.
