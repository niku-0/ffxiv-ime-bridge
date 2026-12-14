# Repo-wide changes and the analyzers

A change that touches the same kind of declaration in many files is made by a
tool that edits the syntax tree, not by find-and-replace. This repository's tool
is the Roslyn analyzer project `tools/FfxivImeBridge.Analyzers` (tests in
`tools/FfxivImeBridge.Analyzers.Tests`). Roslyn is used because the rule needs the
semantic model: a `uint` that holds a keysym and one that holds a keycode are told
apart by the name and namespace they sit under. The rules and their messages are
the analyzers' own.

## Apply it

1. Build the codemod: `dotnet build tools/FfxivImeBridge.Analyzers`. `dotnet format`
   runs the analyzer it finds already built; it does not rebuild it.
2. Run the fix over the project: `dotnet format analyzers src/FfxivImeBridge/FfxivImeBridge.csproj --diagnostics FFIB0001 --severity info`.
3. Build. The fix changes declarations only, so every use of the old type now fails
   to compile, and the compiler lists them. Edit each by hand: a `.Value` where the
   number is wanted, a `new KeySym(…)` where one is made. Done when `dotnet test` passes.
4. Review the diff for a declaration the rule should not have touched. Add it to the
   table's scope, or a pragma with its reason beside it, and add a case to
   `DomainValueCodeFixTests`.

Format specifiers on an interpolated struct are ignored: `$"{vk:X2}"` prints the
struct's `ToString()`, not hex. After a type change, search the interpolations and
log templates that format the value and read `.Value`.

## Make a new codemod

1. Write the test first, in `DomainValueCodeFixTests`: the source, the diagnostic
   with its location, and the fixed source. Add a name it must not touch, left alone.
2. Run it and see it fail against the unfixed analyzer.
3. Add the entry to `DomainValues.All`, or a new analyzer beside `DomainValueAnalyzer`
   for a different shape of change.
4. Keep the code fix's title and `equivalenceKey` the same for every fix of one
   diagnostic id: `dotnet format` applies the fixes whose key and title match the
   first one, so a key per domain fixes one domain per run.
5. A fix names the type with `global::` and the simplifier. Where the namespace is
   not imported it leaves a partly qualified name (`Fcitx.ScanCode`); add the `using`
   by hand.
6. Run `dotnet test tools/FfxivImeBridge.Analyzers.Tests`.
