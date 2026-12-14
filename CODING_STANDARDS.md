# Coding standards

Read during review. The generic smells (duplication, speculative generality, and so on) come from `/code-review`'s baseline; this file holds only this repo's conventions.

## Comments state the invariant

A comment in `src/` says what holds and why, as true today. It cites its source:

- A decision with alternatives points to its ADR: `(ADR-0004)`.
- A claim resting on an in-game measurement cites the archived ticket by path: `<c>.scratch/ffxiv-ime-bridge/issues/03-keyboard-capture-no-double-input.md</c>`.

Flag history narration ("used to wait", "round 4", "the in-game check asked for it"), bare ticket or milestone references ("ticket 14", "M1"), and changelog-style summaries in doc comments. That history belongs in the commit message.

## A state with fields valid only in some cases is a closed type

When a doc comment says "set iff …", "null unless …" or "only meaningful when …", the state is a closed type, not one type with optional fields. It is an abstract record with a private constructor, sealed cases nested in it that hold only their own fields, and an abstract `Match<T>` taking one function per case (each case's override calls its own). Consumers call `Match`; a switch with a discard arm over such a type is a defect, because adding or removing a case must break the build at every consumer. The build enforces both halves: FFIB0002 fails an `is`, `as`, cast, type pattern or switch arm that names a case outside the type's own declaration (`nameof` and constructing a case stay allowed), and FFIB0003 fails an abstract record that sealed records derive from unless it is closed. Examples: `SplicePlan`, `KeyAnswer`, `GateDecision`, `HitRegion`, `CompositionPlan`, `SessionLink`.
