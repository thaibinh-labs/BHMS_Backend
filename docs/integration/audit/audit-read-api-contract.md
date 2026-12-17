# Audit API

Read-only access to audit history. Request and response fields are in the API reference at
`/scalar`. This page holds the rules. There are no routes that change audit records.

## Routes

All need `audit.read` and are `private, no-store`.

| Route | Returns |
| --- | --- |
| `GET /api/v1/audit-events` | Events |
| `GET /api/v1/audit-events/{eventId}` | One event with its changes |
| `GET /api/v1/audit-events/actors` | People to filter by |
| `GET /api/v1/audit-events/filter-options` | Actions, resource types, outcomes and actor kinds |

## Filtering and paging

- Filters are exact and case-sensitive. A resource ID needs its type.
- `fromUtc` is inclusive, `toUtc` exclusive, and both are given together. Without dates, the
  central list shows the last seven days; a resource or workflow history shows everything.
- Lists use a cursor, not page numbers: 50 items by default, at most 100. Send the returned
  `nextCursor` back unchanged. Changing a filter starts a new search.
- A cursor does not keep access: each page is checked against the reader's access at that moment.

## What a reader sees

- Staff see events of the Properties where they can read audit. Only the Owner sees events with no
  Property.
- A missing event or Property outside that scope returns 404.
- Each field is shown only if its producer allows it for this reader. Unknown actions and fields
  are redacted, also for the Owner. See [visibility policy](../../architecture/audit-visibility-policy.md).
- `current` names on actors, resources and Properties are today's names, not the names at the time.
  They are null when unknown or not allowed, which does not mean the record was deleted.
- `actorAccessSnapshot` is what the actor held at the time. `isRedacted` says some of it is hidden.
- Business names are returned as stored. Clients translate codes, not names, and never filter by
  label text.

## Neutral detail references and Access values

`references` lists the Properties and users named in the visible values, each with `type`, `id`,
`propertyId` and `current`. Clients use only these to show names, and fall back to the ID.

`changes[].before` and `after` are the stored strings. For Access changes they are encoded:

| Field | Encoding |
| --- | --- |
| `Assignments` | `propertyId:role:`, separated by `;`. Role is `Manager` or `CashierAccountant`. Events before 2026-11-26 hold a role ID and maybe extra capabilities |
| `RoleId` | One GUID, or null |
| `Grants`, `Capabilities` | Capability keys separated by commas; empty means none |
| `DeactivatedStaffIds` | GUIDs separated by commas; empty means none |

Null means the value was absent. A malformed value is shown as plain text.

## Indexes

The audit read indexes are built concurrently. If a build is interrupted, drop the invalid indexes
with `DROP INDEX CONCURRENTLY` and run the migration again. Never edit
`__EFMigrationsHistory` or the audit table.
