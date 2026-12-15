---
status: accepted
---

# Committed text goes into the game's own Text Field; the plugin never sends chat

## Decision

On Commit the plugin writes the committed text into the focused native Text
Field, the Chat Box or any other field, one-line or multi-line, that ADR-0005 admits, and does
nothing else: the user presses Enter and the game sends, or Search or Save and
the game acts. The Preedit is positioned relative to that input's cursor.
Channel selection, slash commands, length limits and input history stay the
game's responsibility; the plugin only refuses a Commit that would pass the
limit, counting lines as well as characters and bytes in a multi-line field.
A multi-line field keeps its existing line breaks around the Commit, and the
Cursor, and so the Preedit, is on the line that holds it, not the first.

Outside the Chat Box the plugin tells the field's window that the text changed,
the notice the game's own typing sends, so a search or macro window sees the
text. It never sends Enter or any other notice that would run the window's
action. The write goes to the field that had focus when the Composition began;
if focus has moved, the Commit is dropped, never written to another field,
except that a Chat Box Commit still goes to the Chat Box, which the game lets the
plugin address without focus.
Typed text outside the Chat Box is never logged or traced.

## Considered options

- **Keep the assembled message in a plugin buffer and send it through a
  chat-sending function**, as the original spec had. Dalamud has no official
  chat-send API; the plugins that send use a game-function signature. That puts
  the plugin in automation-adjacent territory, with real policy and account risk
  for users. Rejected.
