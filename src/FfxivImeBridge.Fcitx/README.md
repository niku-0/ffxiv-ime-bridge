# FfxivImeBridge.Fcitx

A Dalamud-free .NET client for fcitx5's D-Bus frontend. The plugin uses it to run a
Japanese composition without going through Wine's IME path; the tests in
`tests/FfxivImeBridge.Fcitx.Tests` run it against the real fcitx5 on the developer's
session bus.

The facts below were verified live against **fcitx5 5.1.22 + fcitx5-mozc 3.34** on
2026-09-17, not taken from documentation.

## Things that are easy to get wrong

- **Input-method state is per context** (fcitx5 default `ShareInputState=No`).
  `Controller1.CurrentInputMethod` describes the *focused* context and is empty when
  none is; `SetCurrentIM` only takes effect on a focused context. A new context starts
  on the group's default (the keyboard layout), so a client that wants Mozc has to
  switch after `FocusIn` or let the user do it.
- **fcitx5's input-method popup arrives as aux text.** On a switch, or on a Mozc mode
  change with nothing composed, `UpdateClientSideUI` carries fcitx5's popup
  (`あ (Direct)`) as `auxUp` with no preedit or candidates, and clears it a second
  later. The text is localized and shaped by the global config, so it is no source for
  the mode.
- **Candidate text carries Mozc's annotation** (`か [ひらがな]`, `（火） [[全] 火曜日]`);
  only the word is committed. Labels are `1. `, `2. ` … for the conversion list and
  empty for the prediction list, where `SelectedCandidate` is -1 until the user starts
  cycling.
- Mozc's first Space converts (highlighted segment, no list); the second opens the
  candidate list. `HasNextPage` reports paging; `NextPage()` also works.

## Reaching the bus from inside Wine

Verified 2026-09-17 with the transport probe (`tools/FfxivImeBridge.TransportProbe`)
under wine-xiv-staging 10.8 and the Windows .NET 10 runtime Dalamud ships, in a
scratch prefix:

- `DBUS_SESSION_BUS_ADDRESS` and `XDG_RUNTIME_DIR` are visible to the Windows process.
  Wine imports the Unix environment, and XIVLauncher.Core passes it through.
- `new Socket(AddressFamily.Unix, Stream, Unspecified)` and `connect` work through
  Wine's `ws2_32`, with **either** spelling of the path: `/run/user/1000/bus` or
  `Z:\run\user\1000\bus`. No translation is needed.

## Running the tests

They need a session bus with fcitx5 and Mozc, and they focus a context of their own
for about 200 ms per test (your terminal's IME focus comes back when you click it).
They skip automatically when the bus or fcitx5 is missing.

```
dotnet test
```
