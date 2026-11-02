# Stage 2 approved technical decisions

| Metadata | Value |
| --- | --- |
| Type | decision |
| Status | accepted |
| Owner | Properties / backend technical decisions |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-30 (paired Room location amendment; verification recorded separately) |

These are the accepted S2-D01–S2-D16 checkpoint decisions, not a second business decision log.
Room creation, update, lifecycle and read paths apply the Room field, Money, state and hierarchy decisions. DEC-074 supersedes the
older role/scope administration model. Current session routes use `/api/v1/users`.

The [original entry-gate evidence](../../evidence/stage-2/stage-2-entry-gate-evidence.md) records
the 2026-09-05 execution and is not current runtime evidence.

The table preserves accepted checkpoint wording. S2-D09's legacy session-route exception is
historical; use the [current Identity contract](../../integration/users/identity.md). Apply S2-D12
through [DEC-074 onboarding and delegated administration](../../integration/access/property-authorization.md);
the earlier scope-assignment text does not grant delegates global onboarding authority.

## 3. Locked Stage 2 decisions

| ID | Decision | Consequence |
|---|---|---|
| `S2-D01` | One P1 installation/database is one management scope. | `Property.NormalizedCode` is globally unique in the database. SaaS tenancy is not inferred. |
| `S2-D02` | Business code input is trimmed, the trimmed spelling is preserved for display, and comparison uses a separately persisted `ToUpperInvariant()` value. | Application and PostgreSQL use the same deterministic normalized value. No case-insensitive collation is required for correctness. |
| `S2-D03` | Codes accept printable Unicode, internal spaces, and punctuation; control characters are rejected. No narrower character pattern is invented in P1. | Existing Vietnamese/business naming needs are not silently constrained. Uniqueness still uses the normalized value. |
| `S2-D04` | All new entity IDs are GUID v7. | The first business migration follows the established Domain/Identity convention. |
| `S2-D05` | Money is a small value object containing a non-negative `long` VND amount. Other currencies are rejected in P1. | No floating-point/decimal currency ambiguity; a future currency field can extend the value object without changing P1 units. |
| `S2-D06` | Area is nullable `decimal(10,2)` and must be positive when present. | Maximum representable area is `99,999,999.99`; values are rounded only by explicit validation, never silently by persistence. |
| `S2-D07` | Room type is a required trimmed label on `Room`, not a separate entity. | No speculative RoomType lifecycle/table is added. |
| `S2-D08` | Every mutable MG-01 aggregate exposes required `uint Version`, mapped by Npgsql `IsRowVersion()` to PostgreSQL `xmin`. | Create/read responses return the version; update/lifecycle requests require it; stale writes map to `409 concurrency_conflict`. |
| `S2-D09` | New Stage 2 routes use lowercase plural resources below `/api/v1`. | Examples: `/api/v1/properties` and `/api/v1/properties/{propertyId}/rooms`. Existing Stage 1 `/api/Users` routes remain compatible and are not a naming template for new routes. |
| `S2-D10` | No Property hierarchy or Room DELETE endpoint is exposed. | Update corrects input; explicit deactivate/reactivate commands preserve identity and history. |
| `S2-D11` | `CreateProperty` requires `property.create` and global management scope, which in P1 is derived only from an active protected Owner assignment. | The request accepts no role/capability/scope claim and never grants implicit scope to a non-global creator. The handler refreshes authoritative actor access inside its transaction. |
| `S2-D12` | Per-user PropertyScope assignment requires `access.users.manage`. | `access.roles.manage` remains limited to Role and RolePermission definitions/mappings despite the broader wording of `WF-PERM-001`. |
| `S2-D13` | Property, Building, Floor, and Room business codes are immutable after creation in P1. | Update DTOs do not contain code. A future code-change workflow requires an explicit product decision and history policy. |
| `S2-D14` | Lifecycle success audit has a required minimized business reason and stable resource code snapshot; denial `ReasonCode` remains a separate machine value. | Inactive history stays understandable without storing request DTOs or entity graphs. |
| `S2-D15` | Availability is derived only from canonical Room status. Occupant count, Occupants, Contracts, and Meters are absent/null extension data until their owning modules exist. | Stage 2 does not persist fake counters or return empty collections as authoritative downstream facts. |
| `S2-D16` | List APIs use a default page size of 20 and maximum of 100 with stable normalized-code-plus-ID ordering. | Scope is applied before filter/count/page; clients cannot request an unbounded collection. |

`S2-D11` deliberately uses the protected Owner assignment only to recover the global-scope invariant.
All ordinary authorization remains capability-based and role names do not authorize use cases.

## 4. Technical field limits

Lengths are evaluated after trimming. Required text that becomes empty is invalid. Optional text
that becomes empty is stored as null. Application validation owns field-level errors; matching
database lengths/checks are the race/bypass defense.

| Field | Contract and persistence limit |
|---|---|
| Property/Building/Floor/Room code | 1–32 characters; persisted display and normalized forms both max 32 |
| Property/Building/Floor name | 1–200 characters |
| Property address | Optional, max 500 characters |
| Property description | Optional, max 2,000 characters |
| Room type label | 1–100 characters |
| Lifecycle business reason | 1–500 characters |
| Room area | Optional `decimal(10,2)`, greater than 0 |
| Room current rental amount | `long`, 0 through `Int64.MaxValue`, VND |
| Room capacity | `int`, minimum 1; no unsupported business maximum is invented |
| Floor display order | Optional non-negative `int` |
| Search text | Optional trimmed text, max 100 characters |
| Page number / size | Page >= 1; size 1–100; defaults 1 and 20 |

## 5. Public contract rules fixed before Checkpoint 2.1

- The first endpoint is `POST /api/v1/properties`. Its request has exactly `code`, `name`, optional
  `address`, and optional `description`. It does not accept ID, normalized code, status, version,
  audit metadata, role, capability, or scope.
- Its `201 Created` body has exactly `id`, `code`, `name`, `address`, `description`, `status`, and
  `version`. The `Location` header is `/api/v1/properties/{id}`; that detail route is implemented in
  Checkpoint 2.3. Nullable optional fields are returned as null rather than omitted.
- JSON follows the existing ASP.NET Core web defaults; public DTOs, not EF entities, define the
  request and response shape.
- Create returns `201 Created`; update/deactivate/reactivate returns `200 OK`.
- Command responses contain ID, display code, canonical lowercase status, and current version.
- Field/shape errors return `400`; missing capability returns `403`; missing and out-of-scope
  resources share `404`; duplicate/lifecycle/concurrency conflicts return stable `409` codes.
- Resource Property IDs are resolved from persisted relationships. A body `PropertyId` may select a
  parent during creation/filtering, but it is never trusted as authorization evidence.
- A check-then-write transaction must re-read the actor access snapshot and authoritative scope. If
  a whole-transaction retry is later justified, every attempt performs that refresh again.

Checkpoint 2.1's first business migration adds only `Properties` and its model metadata. The table has `uuid Id`
as its primary key; display/normalized code columns of length 32; name, optional address, and
optional description using the limits above; canonical `active`/`inactive` status with named check
constraints `CK_Properties_Status`, `CK_Properties_Code_NotBlank`, and
`CK_Properties_Name_NotBlank`; technical `Created`, `CreatedBy`, `LastModified`, and
`LastModifiedBy` columns; and explicit `uint Version` mapped to PostgreSQL `xmin`. The unique index
is named `UX_Properties_NormalizedCode`. It does not add Building, Floor, Room, PropertyScope, or
future-module placeholders. Property create audit uses the existing audit table and includes the
code as a minimized field change; the dedicated lifecycle reason/resource-reference schema change
is added before Checkpoint 2.4, when it gets its first required consumer.

The planned executable evidence for these decisions is maintained in
[`stage-2-traceability-checklist.md`](../traceability/stage-2-traceability-checklist.md).

## Room creation boundary (checkpoint 2.6)

Follow `WF-ROOM-001`: all selected ancestors must be active when creating either an available or
inactive Room. Checkpoint 2.6 delivered POST creation; 2.7/2.8 add update, lifecycle and reads. The
creation response remains compatible and its Location resolves to detail. The availability-search
clause of `AC-MG01-001` requires the 2.8 production read-path evidence.
See the [Room API contract](../../integration/properties/room-contract.md).

## Room update/read boundary (checkpoints 2.7–2.8)

All Room updates require active selected ancestors; inactive Rooms remain editable under active
ancestors. Property/code identity is immutable. PUT replaces nullable area/location values, and
same-Property relocation is permitted while no downstream history source exists. Type-label filters
are exact trimmed case-sensitive matches. Optional location filters are independent and combine
with other filters using AND, including canonical availableOnly. Room operations authorize the explicit route Property before validation and constrain Room identity
to that Property in handlers. Mutations repeat authorization inside their transactions. Downstream
collections remain absent and occupant count remains null.

## Explicit Property context correction (2026-10-21)

Room create/list/detail/update/lifecycle use `/api/v1/properties/{propertyId}/rooms` and existing
Property authorization. This supersedes flat creation/item routes and persisted-Room context
inference. Creation no longer accepts Property identity in its body. The subsequent approved
refinement removes flat GET discovery too: every Room request must select a Property. Building/Floor remain optional Room
locations. Global Owner, delegated access and Audit boundaries are unchanged. See the
[correction evidence](../../evidence/stage-2/room-property-context-correction-evidence.md).

## Paired Room location amendment (2026-10-30)

The user-approved [DEC-021 amendment](../../../../BHMS_Specifications/00-foundation/decision-log.md#approved-amendment--2026-10-30-paired-room-location)
supersedes building-only Room locations. Create/update accepts either neither location ID or both
non-empty IDs. Domain and request validation enforce the pair; PostgreSQL enforces matching
nullability through a forward migration. Existing scoped foreign keys and mutation/lifecycle
contracts remain authoritative. No legacy accommodation or automatic data conversion is added.

The optional `independentOnly` read filter defaults false; true requires both IDs absent and cannot
combine with an ID filter. Predicates run before counts/pagination. See the current
[Room API contract](../../integration/properties/room-contract.md) and
[verification evidence](../../evidence/stage-2/paired-room-location-evidence.md).
