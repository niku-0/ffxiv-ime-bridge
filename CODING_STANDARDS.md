# Coding standards

This file holds only this repo's conventions.

## A state with fields valid only in some cases is a closed type

When a doc comment says "set iff …", "null unless …" or "only meaningful when …", the state is a closed type, not one type with optional fields. It is an abstract record with a private constructor, sealed cases nested in it that hold only their own fields, and an abstract `Match<T>` taking one function per case. Consumers call `Match`, and a switch with a discard arm over such a type is a defect: adding or removing a case must break the build at every consumer.
