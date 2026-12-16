# FFXIV IME Bridge: terms

**Text Field**: A focused text input of the game's own, one-line or multi-line, whose own IME flag is on, such as the market board search, a macro name or a letter; the plugin composes in it like in the Chat Box while its Field Group is on. Fields with the flag off and Keybound Brawler's input are not Text Fields.
_Avoid_: input box, edit box, search box (one kind of Text Field)

**Chat Box**: The game's own native chat text input, the Text Field that comes first and the only one where typed text may be logged; the slash rule applies here and at the start of a macro line.
_Avoid_: chat window, chat log (the message history, not the input)

**Field Group**: Which of two settings a Text Field other than the Chat Box follows: game and system (searches, the Support Desk, share codes) or player and social (everything else). A field whose group is off takes no Forwarding and no Toggle Key.
_Avoid_: category, field type

**Input Context**: The per-client session with fcitx5, created over D-Bus, that owns focus, key processing and composition state for this plugin.
_Avoid_: IC, IME session, connection

**Composition**: The span from the first forwarded keystroke to a commit or cancel, while fcitx5 owns the typed keys.
_Avoid_: conversion, typing session

**Preedit**: The uncommitted text fcitx5 asks the plugin to display during a Composition, with per-segment formatting, drawn in the Chat Box's own green in every Text Field.
_Avoid_: composition string, pre-edit, buffer

**Candidate**: One alternative conversion fcitx5 offers for the current Preedit segment.
_Avoid_: suggestion, option, completion

**Commit**: The final text fcitx5 hands over; the Preedit empties and the text becomes ordinary Text Field content. A Commit that arrives after focus moved to another field is dropped, except that a Chat Box Commit still goes to the Chat Box.
_Avoid_: confirm, accept, insert

**Native Write**: Placing committed text into the focused Text Field at the Cursor and leaving the Cursor after it, then, outside the Chat Box, telling the field's window its text changed; the plugin never sends it, the user's Enter does.
_Avoid_: insert, paste, send, SetText

**Cursor**: The Text Field's insertion point, a character index and a point on screen, on the line that holds it in a multi-line field; not the mouse pointer.
_Avoid_: caret, insertion point, text position

**Forwarding**: The plugin state in which keys typed into the focused Text Field go to the Input Context instead of the game, one switch for the Chat Box and every Text Field whose Field Group is on; fcitx5's own active or inactive state keeps working inside it.
_Avoid_: IME mode, Japanese mode, enabled

**Degraded**: Forwarding with nothing behind it, because fcitx5 is gone or not answering; keys reach the game while the user's Forwarding choice is kept for when fcitx5 returns; it ends on the next Text Field focus.
_Avoid_: disconnected, offline, paused, fallback mode

**Inert**: The plugin with no session because the Transport Ladder failed; every Text Field is vanilla, and only a Reconnect leaves this state.
_Avoid_: disabled, dead, unavailable

**Reconnect**: Tearing down what is left of the session and climbing the Transport Ladder again; the way out of Inert and of a dead bus connection.
_Avoid_: retry, reload, restart

**Toggle Key**: The modifier-and-key chord that flips Forwarding while the Chat Box or a Text Field whose Field Group is on has focus, matched by scancode so it names a physical key; swallowed from the game.
_Avoid_: hotkey, keybind, shortcut

**Indicator**: The single-glyph badge beside the channel name in the Chat Box that shows the input method whenever Forwarding is on, whichever Text Field has focus or none, its Field Group on or off; other Text Fields have none of their own; for Mozc it shows the mode from fcitx5's tray icon (あ hiragana, A direct input, 半 and 全 for half- and full-width alphanumerics, ア and ｱ for full- and half-width katakana), and A for a keyboard layout.
_Avoid_: status icon, mode label, overlay

**Slash Bypass**: The rule that a leading `/` and the command word after it are never Forwarded into an empty Chat Box or at the start of a line of the Macro window's text, so game commands stay typeable; the Input Context is told only of each such key's release. It applies nowhere else.
_Avoid_: command mode, literal mode

**Gate**: The synchronous, per-keystroke verdict, made before the game sees the key, to swallow it or pass it through.
_Avoid_: filter, interceptor, key handler

**Swallow**: Dropping an input event so the game never receives it; a key's release goes the way its press finally went, and each auto-repeat is decided afresh.
_Avoid_: block, eat, drop, consume, intercept

**Overflow**: Committed text that would push a Text Field past the game's length limit; it is refused, never truncated, and the user is told by how much; in a multi-line field the game's line limit counts too.
_Avoid_: truncation, excess

**Transport Ladder**: The ordered ways of reaching the session bus from inside Wine, tried top to bottom on load until one works; each way is a Rung.
_Avoid_: fallback chain, connection strategy, probe

**Native Path**: Wine's XIM to `WM_IME_*` route that the game already uses; the plugin never uses it and only keeps it out of the way.
_Avoid_: legacy path, Wine IME
