# Meter API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-04 specification](../../../../BHMS_Specifications/01-domain/meter-service-specification.md) section 13; DEC-088 and DEC-090 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 5 plan](../../implementation/plans/stage-5-implementation-plan.md) |
| Last reviewed | 2026-11-30 (slice A implemented: Meters with initial and replacement readings) |

Covers Meters: create with the initial reading, update, stop and resume, replace, search and
detail. Billing periods, periodic readings and handover readings are later slices.
Errors follow the [Problem Details contract](../api-error-contract.md); paging follows
[pagination](../pagination.md).

## Concepts

- **Meter:** an `electricity` or `water` Meter of one Property. `kind` is `room` (a Room Meter,
  exactly one Room) or `master` (a master Meter, at least two different Rooms of the Property).
- **Unit:** fixed by the utility, `kwh` for electricity and `m3` for water. It is never an input.
- **Coverage is fixed:** the Rooms of a Meter never change after creation, because its initial
  reading belongs to that coverage. Another coverage needs another Meter (MG-04 section 13.4).
- **One active Meter per Room, kind and utility:** a Room has at most one active Room Meter and at
  most one active master Meter for each utility (owner decision of 2026-11-30, MG-04 section 13.4).
  The database enforces it.
- **Status:** `active`, `inactive` or `replaced`. `replaced` is final.
- **Reading:** a whole number, never negative, on a date. A valid reading is `official` at once.
  This slice writes the contexts `initial`, `replacement_out` and `replacement_in`; the response
  may later also show `periodic`, `move_in` and `move_out`, and the status `superseded`.
- **Reading order:** a new reading of a Meter is not in the future (Asia/Ho_Chi_Minh), not before
  the latest official reading of that Meter, and not below it. The same day and value are allowed.

## Capabilities

All routes use contextual capabilities at the route Property.

| Route | Needs |
| --- | --- |
| Create, update, set status, replace | `billing.manage` (Owner and Manager) |
| Search, detail | `billing.read` (Owner, Manager and Cashier) |

## Routes

Base: `/api/v1/properties/{propertyId}/meters`. A Meter is found only under its own Property: the
same `404 resource_not_found` answers a missing Meter and one of another Property.

| Method and path | Purpose | Success |
| --- | --- | --- |
| `POST /` | Create a Meter with its initial reading | `201`, `{id, propertyId, code, status, version}` |
| `POST /search` | List and filter | `200`, page of summaries |
| `GET /{meterId}` | Detail | `200` |
| `PUT /{meterId}` | Change code, serial and note | `200`, same body as create |
| `PUT /{meterId}/status` | Stop or resume | `200`, same body as create |
| `POST /{meterId}/replace` | Replace with a new Meter | `201`, the new Meter, same body as create |

### Create

`Idempotency-Key` is required (DEC-080). The receipt holds the id, Property, code, status and
version only.

| Field | Rule |
| --- | --- |
| code | Required, up to 32 characters, unique in the Property whatever the status, case-insensitive. Duplicate is `409 duplicate_resource` |
| utility | Required, `electricity` or `water` |
| kind | Required, `room` or `master` |
| roomIds | Required. One Room for `room`, two or more different Rooms for `master`, all of this Property. Otherwise `400 validation_failed` on `RoomIds` |
| initialReadingDate | Required `YYYY-MM-DD`, not in the future (`400` on `InitialReadingDate`) |
| initialReadingValue | Required, `>= 0` |
| serial | Optional, up to 64 characters, unique among active Meters of the Property, case-insensitive. Duplicate is `409 duplicate_resource` |
| note | Optional, up to 500 characters |

A covered Room that already has an active Meter of the same kind and utility returns
`409 lifecycle_conflict`. The initial reading is the baseline for every later consumption,
including Contracts that started before the Meter existed.

### Update

Body: `code`, `serial`, `note` and `version`. Utility, kind and coverage never change. The same
uniqueness rules as create apply. A request that changes nothing returns the same version and
records no audit. A stale `version` returns `409 concurrency_conflict`.

### Status

Body: `isActive`, `reason` (required, as for other status changes) and `version`.

- `isActive=false` stops an active Meter; its coverage no longer counts as active.
- `isActive=true` resumes an inactive Meter. It is refused with `409 lifecycle_conflict` when a
  covered Room has meanwhile got another active Meter of the same kind and utility, and with
  `409 duplicate_resource` when its serial is now used by another active Meter.
- A `replaced` Meter returns `409 lifecycle_conflict`.
- Asking for the current state returns it unchanged, with no audit.

### Replace

Body: `code` (of the new Meter), `replacementDate`, `finalReadingValue`, `initialReadingValue`,
`reason`, `version` (of the old Meter), optional `serial` and `note` of the new Meter.

In one transaction the old Meter gets a `replacement_out` reading and becomes `replaced`, and a
new active Meter with the same utility, kind and Rooms starts with a `replacement_in` reading on
the same date. The old index is never continued.

| Check | Error |
| --- | --- |
| The old Meter is not `active` | `409 lifecycle_conflict` |
| `replacementDate` in the future or before the old Meter's latest reading | `400` on `ReplacementDate` |
| `finalReadingValue` below the old Meter's latest reading | `400` on `FinalReadingValue` |
| The new code or serial is taken | `409 duplicate_resource` |

The response is the new Meter. The old Meter's detail names it in `replacedByMeterId`; the new
one names the old in `replacesMeterId`.

### Search

Body: `code` and `serial` (case-insensitive contains), `roomId` (Meters covering that Room),
`utility`, `status`, `page`, `pageSize`. Criteria combine with AND. Scope applies before filters,
`totalCount` and paging. Ordered by code.

Each row: `id`, `code`, `serial`, `utility`, `unit`, `kind`, `status`, `rooms` (`roomId`,
`roomCode`, by Room code), `latestReadingDate`, `latestReadingValue` (latest official reading) and
`version`.

### Detail

`id`, `propertyId`, `code`, `serial`, `note`, `utility`, `unit`, `kind`, `status`, `rooms`,
`replacesMeterId`, `replacedByMeterId`, `readings` and `version`. Each reading has `id`,
`context`, `readingDate`, `value`, `status` and `recordedAt`, oldest first.

## Audit

Each change writes one audit event on success with the actor, time and Property. Reading values
are never recorded.

| Action | Resource | Recorded |
| --- | --- | --- |
| `meter.create` | `Meter` | `Code`, `Utility`, `Kind` |
| `meter.update` | `Meter` | `ChangedFields`: names of the changed details |
| `meter.status.set` | `Meter` | `Status`, the reason and the Meter code |
| `meter.replace` | `Meter` (the old Meter) | `Status`, the reason and the Meter code |

## Not in this slice

Handover readings are in the [Contract contract](../contracts/contract-contract.md). Periods, periodic readings and
corrections are in the [billing period contract](billing-period-contract.md), which also covers
the open-period check on stopping a Meter.
