---
status: accepted
---

# Mouse input for the overlay goes through the message hook, not an ImGui window

## Decision

The Preedit and the candidate list are drawn on ImGui's foreground draw list: no
window, no widgets, nothing that can take focus. Clicks and the wheel over them
are handled inside the `DispatchMessageW` hook, the same detour the Gate lives in
(ADR-0002), by hit-testing the last frame's rects. A hit is swallowed, so the game
never sees the press, its release or the wheel. A left click on a row selects
that candidate; a click on `▲` or `▼`, or the wheel, pages; a click on the Preedit
does nothing; everything else passes untouched. The layout plan carries the hit
regions to the input layer, and that dependency is the part that is hard to undo.
(`v0.1.2:.scratch/ffxiv-ime-bridge/issues/16-mouse-selection.md`)

## Considered options

- **An invisible ImGui window over the list with `NoFocusOnClick`/`NoNav`**, the
  usual Dalamud way. ImGui learns of a click in Dalamud's WndProc, which runs
  after the real `DispatchMessageW` has already given the message to the game's
  window procedure; by then the game may have moved the Cursor or unfocused the
  Chat Box. Dalamud's mouse capture is per frame and all-or-nothing, so selection
  could not be made without disturbing native focus. Rejected.
- **Keyboard only.** Rejected: selection without disturbing native focus can be
  met through the hook, so there is no need to give up mouse selection.
