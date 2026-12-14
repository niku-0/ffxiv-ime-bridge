---
status: accepted
---

# Committed text goes into the game's own chat box; the plugin never sends chat

## Decision

On Commit the plugin writes the committed text into the native chat box's text
input and does nothing else: the user presses Enter and the game sends. The
Preedit is positioned relative to that input's cursor. Channel selection, slash
commands, length limits and input history stay the game's responsibility.

## Considered options

- **Keep the assembled message in a plugin buffer and send it through a
  chat-sending function**, as the original spec had. Dalamud has no official
  chat-send API; the plugins that send use a game-function signature. That puts
  the plugin in automation-adjacent territory, with real policy and account risk
  for users. Rejected.
