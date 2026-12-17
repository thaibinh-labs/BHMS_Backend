# ADR-001: Rules for business records

**Status:** Accepted

## Decision

- IDs are version 7 GUIDs.
- Money is a `long` amount in VND. Prices and balances are never negative. Invoice adjustments
  and allocation reversals are stored as signed amounts.
- Business codes are trimmed, shown as typed and compared through a stored upper-case value.
  Property, building, floor and room codes cannot be changed after creation. A meter code can be
  corrected.
- Mutable records carry `uint Version`, mapped to PostgreSQL `xmin`. A stale write returns 409.
- Properties, buildings, floors and rooms are deactivated, not deleted.
- A resource the user cannot see returns the same 404 as one that does not exist.

## Consequences

History keeps its references, and clients must send the version they read when they update.
