---
status: accepted
---

# A Text Field's limits sort it into a Field Group

## Decision

Two settings decide where Forwarding reaches besides the Chat Box: one for game
and system fields, one for player and social fields. The Chat Box is in neither.

A Text Field is a game and system field when the game gives it one line
(`MaxLine` 1, not multi-line) and no byte limit (`MaxByte` 0), which is how its
search boxes are set up, or when its window is `SupportDesk`, `SupportDeskEdit`
or `TofuImport`, whose text only the game or its support team reads. Every other
Text Field is a player and social field, including one a later game patch adds
that is not set up like a search box. Names and notes only the player reads, such
as a macro name, are player fields.

The flag of ADR-0005 still decides which fields count at all; the group only says
which setting a counted field follows. A field whose group is off is handled as no
field: keys and the Toggle Key pass to the game, a composition is cancelled, and
the Indicator keeps showing.

Until the user chooses, player fields are on, and game fields are on only with a
Japanese client: the game searches in the client's language.

## Considered options

- **A setting for every field.** Too many to be worth setting.
- **A third setting for names and notes only the player reads.** It would separate
  them from what others read, for one more choice to make. Rejected.
- **A list of every game field's window.** It would miss the next search box a
  patch adds, which the limits sort by themselves. A wrong entry or a wrong sort
  costs little either way: the field follows the other checkbox and is never lost.
