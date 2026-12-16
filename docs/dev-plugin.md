# Building and loading the dev plugin

## Build

    dotnet build src/FfxivImeBridge            # bin/Debug/FfxivImeBridge.dll
    dotnet build src/FfxivImeBridge -c Release # also bin/Release/FfxivImeBridge/latest.zip

The plugin builds on `Dalamud.NET.Sdk`, which takes Dalamud's assemblies from
`$DALAMUD_HOME`, else `~/.xlcore/dalamud/Hooks/dev/` (XIVLauncher.Core), and fails
the build if that folder is missing. `FfxivImeBridge.Fcitx.dll` and
`Tmds.DBus.Protocol.dll` are copied to the output, because Dalamud resolves a
plugin's dependencies from its own folder. The tests find Dalamud the same way.

`FfxivImeBridge.json` is the manifest. The packager copies it to the output and
fills in `AssemblyVersion` from `<Version>`, and `DalamudApiLevel`, which must equal
the running Dalamud's major version (15). Dalamud does not replace the installed
manifest with the `repo.json` entry, so the two must agree; the release workflow
makes `repo.json` from the manifest.

## Load it in the game (XIVLauncher.Core, Dalamud 15)

Dalamud scans only the locations listed in `DevPluginLoadLocations`. Add one from
inside the game, because Dalamud rewrites its config file when it saves settings:

1. `/xlsettings` → Experimental → Dev Plugin Locations: add the Windows spelling of
   the DLL path, such as `Z:\home\<user>\ffxiv-ime-bridge\src\FfxivImeBridge\bin\Debug\FfxivImeBridge.dll`,
   then Save and Close.
2. `/xlplugins` → Dev Tools → Installed Dev Plugins → enable **FFXIV IME Bridge**. It
   loads immediately and runs the transport ladder.
3. `/imebridge debug` opens the debug window. Its Transport tab shows the ladder;
   `/imebridge probe` runs it again, and **Copy ladder** puts it on the clipboard with
   the home directory shortened to `~`. Bare `/imebridge` opens settings. Each step is
   also written to `~/.xlcore/logs/dalamud.log` as `Transport ladder: …`.

## Reload

Rebuild, then use the plugin's **Reload** in `/xlplugins` → Installed Dev Plugins.
Turning on *Automatic reloading* in the plugin's dev settings
(`DevPluginSettings.AutomaticReloading`) makes Dalamud reload on every build instead.

On unload the plugin has 5 s in total to cancel a running ladder, focus out, destroy
its live input context and drop the connection. `Plugin.Dispose` shares one stopwatch
across those steps. If the budget runs out, fcitx5 reaps the context when the
connection drops.

## Commit dates

Commits and tags carry UTC dates (+0000), so a pushed commit does not show its
author's time zone. Turn the checks on once per clone:

    git config core.hooksPath .githooks
    git config hook.redate-utc.event post-merge
    git config hook.redate-utc.command tools/redate-utc.sh

The hooks folder refuses a commit or a rebase that would write another offset, and a
push that would publish one. Run git with `TZ=UTC` set, such as `TZ=UTC git commit`.
When a push is refused, `tools/redate-utc.sh` rewrites the current branch's unpushed
commits so each date reads +0000 at the same moment; the commits get new hashes.

The `hook.redate-utc` lines run that script after every `git merge` on a branch with an
upstream. No hook in the folder checks a merge commit, and a tool that merges for you can
turn the folder off with `core.hooksPath=/dev/null`; a hook set in the config still runs.
It needs git 2.54 or later, and an older git skips it without a word.

## Release

Bump `<Version>` in `src/FfxivImeBridge/FfxivImeBridge.csproj`, replace `Changelog` in
`src/FfxivImeBridge/FfxivImeBridge.json` as `docs/agents/release.md` describes, commit,
tag `v<Version>` and push both. `.github/workflows/release.yml` then checks that the tag
and the changelog are right, runs `dotnet test`, creates the GitHub release with
`FfxivImeBridge.zip` attached, and commits `repo.json` to `main`.

Pull afterwards, because `main` has moved. Never edit `repo.json` by hand. If the run
fails after creating the release, delete the release (not the tag) and re-run the job.

## Without the game

The transport ladder also runs as a console app, on the host or under Wine with the
Windows .NET runtime Dalamud ships:

    dotnet run --project tools/FfxivImeBridge.TransportProbe

    WINEPREFIX=/tmp/imebridge-prefix WINEDLLOVERRIDES="mscoree=b;mshtml=d" \
      ~/.xlcore/compatibilitytool/wine/wine-xiv-*/bin/wine \
      ~/.xlcore/runtime/dotnet.exe \
      tools/FfxivImeBridge.TransportProbe/bin/Debug/net10.0/FfxivImeBridge.TransportProbe.dll

Use a throwaway `WINEPREFIX`, not the game's. `mscoree=b` matters: with the builtin
disabled, Wine refuses to map IL-only assemblies ("Module not found" for
`System.Runtime.dll`).
