# Repo-wide changes and the analyzers

A change that touches the same kind of declaration in many files is made by a tool that edits the syntax tree, not by find-and-replace. This repository's tool is a Roslyn analyzer project with a code fix, `tools/FfxivImeBridge.Analyzers` (tests in `tools/FfxivImeBridge.Analyzers.Tests`), applied with `dotnet format analyzers`. Roslyn is used because the rule needs the semantic model: a `uint` that holds a keysym and a `uint` that holds a keycode are told apart by the name they are declared under and the namespace they sit in, and `int` and `uint` are checked as the type the compiler resolved, not as text.

## What it does today

The project holds six rules. `FFIB0001` has a code fix; `FFIB0002` to `FFIB0006` are build errors with no fix, because the repair is a design choice. Each message names the fix and its source.

| Rule | Fails the build on | Fix |
| --- | --- | --- |
| `FFIB0001` | a bare `int` or `uint` named for a keysym, keycode, scancode, virtual key, code-point index or byte offset | the domain type, below |
| `FFIB0002` | in `src/`, outside a closed type's own declaration, an `is`, `as`, cast, type pattern or switch arm naming one of its cases (`nameof` and constructing a case pass) | call `Match` |
| `FFIB0003` | an abstract record that sealed records in the same assembly derive from, unless it is a closed type: private constructor, cases nested in it, abstract `Match` | make it closed |
| `FFIB0004` | a `UserText.Reveal()` result passed to an `IPluginLog` method other than `Debug` or `Verbose`: as an argument, in an interpolation hole or in a concatenation (a value computed from it passes) | log at `Debug`, or log a byte count |
| `FFIB0005` | a type that references Dalamud, FFXIVClientStructs, InteropGenerator or ImGui symbols and does not carry `[GameEdge]`, the plugin's internal attribute; the Fcitx library has none, so any game reference there fails | mark the type `[GameEdge]`, or move the game access into one |
| `FFIB0006` | a reference from a type in one area to a type in another that `AreaDependencies.txt` does not list; a missing or malformed file fails too | move the type, or list the edge with a one-line reason |

### FFIB0005 and FFIB0006

An area is a namespace below `FfxivImeBridge`: Root is the namespace itself, then Capture, NativeWrite, Rendering and Session in the plugin, and Fcitx and Fcitx.Diagnostics in the library. A reference is a simple name inside a top-level type (its nested types included) that binds to a type or to a member of one, or whose own type, for a field, property, local or parameter, is one. `[GameEdge]` itself is not counted as a dependency on Root. `AreaDependencies.txt` is an `AdditionalFiles` item in `Directory.Build.props`; a line is `From -> To: reason`, and `A <-> B: reason` keeps a two-way pair. Both rules apply to `src/` only, because the test projects do not reference the analyzers.

A closed type is an abstract record with only private constructors and an abstract `Match` (`CODING_STANDARDS.md`). A `Match` a nested layer inherits and leaves abstract counts. The rules apply to `src/` only: the test projects do not reference the analyzers. FFIB0004 follows the text only through those three shapes, not through a local variable that holds it.

### FFIB0001

Rule `FFIB0001` flags a parameter, property, field, local or method whose name says it holds a value that has its own type but is declared as a bare `int` or `uint`:

| Name (first letter folded) | Declared as | Becomes | Where |
| --- | --- | --- | --- |
| `keySym`, `…KeySym` | `uint` | `KeySym` | `FfxivImeBridge` |
| `keyCode`, `…KeyCode` | `uint` | `KeyCode` | `FfxivImeBridge` |
| `scanCode` | `int` | `ScanCode` | `FfxivImeBridge` |
| `virtualKey`, `vk` | `int` | `VirtualKey` | `FfxivImeBridge.Capture` |
| `cursorIndex`, `cursorIndexAfter`, `codePointIndex` | `int` | `CodePointIndex` | `FfxivImeBridge.NativeWrite` |
| `byteOffset`, `…ByteOffset` | `int` | `ByteOffset` | `FfxivImeBridge.NativeWrite` |

The table is `DomainValues.All` in `tools/FfxivImeBridge.Analyzers/DomainValues.cs`. The fix replaces the type and keeps a `?`. It does not touch `const` declarations or `var`.

`FFIB0001` is a warning, and `TreatWarningsAsErrors` makes it a build error in `src/`. It is the guard: a new `uint keySym` parameter does not build.

A name that holds a different thing under a similar name is excluded by the table's namespace scope, or by a `#pragma warning disable FFIB0001` with the reason beside it. `ToggleKey.ScanCode` is the one pragma: it is the set-1 scancode with its `E0` prefix, 16 bits, stored as an `int` in the config file, which is not a `ScanCode`.

## Apply it

1. Build the codemod. `dotnet format` runs the analyzer it finds already built; it does not rebuild it: `dotnet build tools/FfxivImeBridge.Analyzers`.
2. Run the fix over the project: `dotnet format analyzers src/FfxivImeBridge/FfxivImeBridge.csproj --diagnostics FFIB0001 --severity info`.
3. Build. The fix changes declarations only, so every use of the old type now fails to compile; the compiler lists them. Edit each by hand: a `.Value` where the number is wanted, a `new KeySym(…)` where one is made. Done when `dotnet test` passes.
4. Review the diff for a declaration the rule should not have touched. Add it to the table's scope, or a pragma, and add a case to `DomainValueCodeFixTests`.

Format specifiers on an interpolated struct are ignored: `$"{vk:X2}"` prints the struct's `ToString()`, not hex. After a type change, search the interpolations and log templates that format the value and read `.Value`.

## Make a new codemod

Add a case to `DomainValueCodeFixTests` first: the source, the diagnostic with its location, and the fixed source. A rule is done when its test fails against the unfixed analyzer and passes against the fixed one, and a name it must not touch has a test that leaves it alone. Then add the entry to `DomainValues.All`, or a new analyzer beside `DomainValueAnalyzer` for a different shape of change.

- Keep the code fix's title and `equivalenceKey` the same for every fix of one diagnostic id: `dotnet format` applies the fixes whose key and title match the first one, so a key per domain fixes one domain per run.
- A fix names the type with `global::` and the simplifier; where the namespace is not imported it leaves a partly qualified name (`Fcitx.ScanCode`). Add the `using` by hand.
- Run the tests with `dotnet test tools/FfxivImeBridge.Analyzers.Tests`.
