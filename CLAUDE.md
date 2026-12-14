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

### Repo-wide changes

Changing many declarations at once, or a new rule of the "never use a bare number for X" kind: see `docs/agents/codemods.md`. Use the Roslyn analyzer project, never find-and-replace.

### Formatting

CSharpier formats the C# and project files at print width 160 (`.csharpierrc.yaml`, version pinned in `dotnet-tools.json`). Every build formats the sources in place, so run `dotnet build` or `dotnet csharpier format .` after editing. CI (`CI=true`) only checks, and fails on unformatted code. `.git-blame-ignore-revs` lists the one commit that reformatted the repo, so `git blame --ignore-revs-file .git-blame-ignore-revs` skips it.

Style is locked in `.editorconfig` as errors: file-scoped namespaces, `var`, braces only around multi-line bodies, no `this.` qualification, usings outside the namespace, and camelCase private fields with PascalCase constants and static readonly fields. Write the code that way; do not add a `dotnet format` run or an `IDE0055` override.

### Build-enforced rules

The build fails on twelve rules, each with its own bullet below; the severities are in `.editorconfig`, `BannedSymbols.txt` and `Directory.Build.props`:

- **Never send chat (ADR-0001).** `BannedSymbols.txt` bans `UIModule.ProcessChatBoxEntry` and `ShellCommandModule.ExecuteCommandInner`. Write into the native input; never call a send path.
- **The Fcitx library awaits with `ConfigureAwait(false)` (ADR-0002).** CA2007 is an error in `src/FfxivImeBridge.Fcitx` only, not in the tests or the plugin.
- **Keys, text positions and typed text have their own types.** `FFIB0001` (`tools/FfxivImeBridge.Analyzers`) fails the build on a bare `int` or `uint` named `keySym`, `keyCode`, `scanCode`, `vk`, `cursorIndex`, `byteOffset` and the like in `src/`. Use `KeySym`, `KeyCode`, `ScanCode`, `VirtualKey`, `CodePointIndex` and `ByteOffset`. Typed text is a `UserText`: its `ToString()` prints only its length, and `Reveal()` is the one way to print it.
- **A closed type is consumed through `Match`.** `FFIB0002` fails an `is`, `as`, cast, type pattern or switch arm in `src/` that names a case of a closed type outside the type's own declaration; `nameof` and constructing a case stay allowed. Call `Match`. A closed type is an abstract record with only private constructors and an abstract `Match` (`CODING_STANDARDS.md`).
- **An abstract record with sealed cases is a closed type.** `FFIB0003` fails one that sealed records in the same assembly derive from unless it has a private constructor, the cases nested in it and an abstract `Match`.
- **Typed text reaches the log only at Debug or Verbose.** `FFIB0004` fails a `UserText.Reveal()` result passed to an `IPluginLog` method other than `Debug` or `Verbose`, as an argument, in an interpolation hole or in a concatenation. A value computed from it, such as a byte count, passes.
- **Game APIs live in `[GameEdge]` types.** `FFIB0005` fails a type that references Dalamud, FFXIVClientStructs, InteropGenerator or ImGui symbols unless it carries `[GameEdge]`, an internal attribute in the plugin. A marked type is where game references live; host tests exercise one only where it runs without the game, as `Configuration` does. The Fcitx library declares no such attribute, so any game reference there fails. Test projects are outside the rule.
- **A reference between areas is listed in `AreaDependencies.txt`.** `FFIB0006` fails a reference from a type in one area to a type in another unless that file lists the edge with a one-line reason. Areas are the namespaces below `FfxivImeBridge`: Root (`FfxivImeBridge` itself), Capture, NativeWrite, Rendering and Session in the plugin, Fcitx and Fcitx.Diagnostics in the library. `A <-> B` keeps a two-way pair. The file froze the edges the code had when it was written; a new one needs a line with its reason. Test projects are outside the rule.
- **A switch over an enum names every member.** IDE0010 and IDE0072 are errors. A switch statement also needs a `default`. A `default` does not stand in for a member: a new member fails each switch that does not name it. No ADR; the rule is in `Directory.Build.props` and `.editorconfig`.
- **Layout and style are checked, not reviewed.** CSharpier fails CI on unformatted code, and the style rules in the Formatting section fail the build at the offending line.
- **Unused code fails the build or `dotnet test`.** IDE0051, IDE0052, IDE0059, IDE0060, IDE0079 and IDE0005 are errors in `.editorconfig`. `tests/FfxivImeBridge.CodeShape.Tests` loads the src projects and `tools/FfxivImeBridge.TransportProbe` with MSBuildWorkspace and fails on each type or member that no production code names. A test does not count as a use, so a member only a test calls moves into the test project or is deleted. The public members of the Fcitx library that only the library uses are internal. Each skip is named in that test.
- **Doc comments name real symbols.** CS1574 and CS1572 are errors: a `cref` to a missing symbol, or a `param` that names no parameter, fails the build. A nested type is named through its container, such as `Placed.AtCursor`.
