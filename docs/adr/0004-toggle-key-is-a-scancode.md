---
status: accepted
---

# The Toggle Key is a scancode, not a virtual key

## Decision

The chord that flips Forwarding is stored and matched as modifier flags plus a
hardware scancode, by default `Alt` and `0x29`, the key left of `1`. It names a
physical key regardless of keyboard layout: `Alt+§` on a Nordic layout, and the
same key on US, from the same config value. Matching happens in the message hook,
where the scancode is in `lParam` of every `WM_KEYDOWN`. At least one modifier is
required, so a bare letter cannot become the chord.
(`v0.1.2:.scratch/ffxiv-ime-bridge/issues/12-settings-and-persistence.md`)

## Considered options

- **`VirtualKey` with Dalamud's usual key-binding UI.** Familiar, and nearly
  every Dalamud plugin uses it. But `VK_OEM_5` and `VK_OEM_3` land on different
  physical keys per layout, so the default would hold on one layout only and the
  chord would move under a user who switches layouts. `IKeyState` is polled per
  frame, while the hook needs the verdict synchronously, so the match would be
  done in the hook regardless. Rejected.
- **A character (`§`).** It exists only at `WM_CHAR`, and Alt chords produce no
  character. Rejected.
