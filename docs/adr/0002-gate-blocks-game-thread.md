---
status: accepted
---

# The Gate blocks the game thread on fcitx5 and swallows on timeout

## Decision

Swallow-or-pass for a keystroke must be known before `DispatchMessageW`
returns, but fcitx5 answers over D-Bus. The hook blocks the game's main thread
waiting for `ProcessKeyEvent`, capped at 50 ms (about 10 ms measured from inside
Wine, `v0.1.2:.scratch/ffxiv-ime-bridge/issues/02-dbus-from-inside-wine.md`), and
a key that times out is **swallowed**, not passed. Only presses of non-modifier
keys are waited on. Modifier presses, releases and focus calls are sent
fire-and-forget, since D-Bus keeps them in order on one connection. A release's
verdict goes where its press finally went. Three consecutive timeouts, or fcitx5
leaving the bus, put Forwarding into Degraded until the next Text Field focus gain.
The bus connection itself dying is a third Degraded cause, lifted only by a
Reconnect, since nothing on a dead connection can be recreated on a focus gain.

Nothing on the D-Bus completion path may need the game thread. The hook reads the
state snapshot after the wait and does the Native Write there; only out-of-band
signals go through the framework tick.

On direct input the keydown of each printing key is swallowed provisionally and
its character passed, and the Chat Box still inserts it. That was verified
in-game on 2026-09-18
(`v0.1.2:.scratch/ffxiv-ime-bridge/issues/07-gate-asks-fcitx5.md`). The same
rule now covers every Text Field the plugin admits, but the direct-input result
was checked only in the Chat Box; other fields are for the in-game check to
confirm.

The Gate acts for one Text Field at a time, the focused one. Moving focus
straight to another field cancels the Composition before the next key is asked,
and a Commit that arrives after the move is dropped, except that a Chat Box
Commit still goes to the Chat Box. Keys typed with no admitted field focused
pass untouched.

## Considered options

- **Never block; re-inject unhandled keys.** Swallow every text key at once, ask
  fcitx5 asynchronously, post back what it declines. No stall, but a re-injected
  key lands after later keys that passed directly, so `ka` can reach the Chat Box
  as `ak`. Rejected: reordering is a correctness bug in a text field.
- **Pass through on timeout.** A slow fcitx5 may still consume the key into the
  Preedit after the game has inserted it, a double input inside a Composition.
  Rejected: a lost keystroke is visible and recoverable, a doubled one is not.
