---
status: accepted
---

# The game's own IME flag decides which Text Fields the plugin takes

## Decision

A focused `AtkComponentTextInput` is a Text Field the plugin composes in when its
own `EnableIME` flag is on, whether its `MultiLine` flag is on or off. The Chat Box counts
whatever its flags read, as it always has. The Keybound Brawler window,
`KTGInput`, never counts. A field the game marks IME-off, such as a character
name or a share code, gets every key untouched.

The flag is read from the focused field each time focus is read, because the
game changes it at run time. No list of windows decides which fields count.

The slash rule applies where the game reads commands: an empty Chat Box, and
the start of a line of the Macro window's text, component node 119. Everywhere
else a slash goes to fcitx5 like any other key.

Forwarding stays one switch. It reaches the Chat Box and every Text Field whose
Field Group is turned on; in a field whose group is off, every key goes to the
game. How fields are sorted into groups, by their limits and three window names,
is [ADR-0006](0006-a-fields-limits-sort-it-into-a-group.md).

## Considered options

- **A list of field names kept in the plugin.** It would miss every field a
  later game patch adds, and go stale as windows are renamed. Rejected: the game
  already states for each field whether an IME is allowed.
- **Every text input.** Fields the game marks IME-off, such as character names,
  would take Japanese the game itself refuses there. Rejected.
- **Keybound Brawler's input, writing text without key presses.** Another
  plugin's author reports that this got players removed for inactivity. Rejected:
  `KTGInput` stays plain, whatever its flag says.
