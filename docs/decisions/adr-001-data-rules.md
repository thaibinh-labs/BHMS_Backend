# ADR-001: Rules for business records

**Status:** Accepted

## Decision

- IDs are version 7 GUIDs.
- Money is a non-negative `long` amount in VND. Other currencies are rejected.
- Business codes are trimmed, shown as typed and compared through a stored upper-case value. A
  code cannot be changed after creation.
- Mutable records carry `uint Version`, mapped to PostgreSQL `xmin`. A stale write returns 409.
- Properties, buildings, floors and rooms are deactivated, not deleted.
- A resource the user cannot see returns the same 404 as one that does not exist.

## Consequences

History keeps its references, and clients must send the version they read when they update.
