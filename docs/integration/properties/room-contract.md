# Room API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-01 specification](../../../../BHMS_Specifications/01-domain/property-room-specification.md); [Stage 2 decisions](../../implementation/decisions/stage-2-entry-gate-and-decisions.md) |
| Last reviewed | 2026-10-30 (paired location and independent-room filter; dated verification recorded separately) |

## Route and payload

`POST /api/v1/properties/{propertyId}/rooms` authenticates and requires contextual `property.manage` under
[DEC-074](../access/property-authorization.md). Web owns
[CreateRoomRequest and RoomResponse](../../../src/Web/Contracts/RoomContracts.cs).

| Request field | Contract |
| --- | --- |
| propertyId (route) | Required UUID selecting the Property; authorized on the server; absent from the creation body |
| buildingId / floorId | Both null/omitted, or both non-empty UUIDs; every selected ancestor must match the branch |
| code | Required trimmed display code, 1–32 characters, no controls; uppercase normalized uniqueness within Property |
| typeLabel | Required trimmed label, 1–100 characters, no controls |
| area | Optional positive decimal, at most two decimal places, maximum 99,999,999.99 |
| currentRentalAmount | Required integer VND amount, 0 through Int64.MaxValue |
| capacity | Required integer, at least 1 |
| status | Required canonical `available` or `inactive`; no other initial state |

All selected ancestors must be active for either initial status, following `WF-ROOM-001`.
Rooms are independent under a Property (both location IDs null), or select both Building and Floor.
Building-only and Floor-only values are rejected on create and update under the approved
[DEC-021 amendment](../../../../BHMS_Specifications/00-foundation/decision-log.md#approved-amendment--2026-10-30-paired-room-location).
The pair rule reports `FloorId`; empty UUID errors retain their corresponding ID field.
Request IDs select resources; they never prove authorization or branch ownership.

Success returns `201 Created`, `Location: /api/v1/properties/{propertyId}/rooms/{id}`, and the fields `id`, `propertyId`,
`buildingId`, `floorId`, `code`, `typeLabel`, `area`, `currentRentalAmount`, `capacity`, `status`,
and persisted `uint version`. Nullable location/area fields remain null. Version uses PostgreSQL
`xmin`. Availability derives from canonical status; no occupant count or downstream collections
are fabricated.

The Location resolves to scoped detail. Downstream Contract, Occupancy and Meter behavior remains
outside this slice. No DELETE or generic status-setting route is exposed.

## Update and lifecycle

| Method/path | Payload and behavior |
| --- | --- |
| PUT /api/v1/properties/{propertyId}/rooms/{roomId} | Required typeLabel, currentRentalAmount, capacity and version; nullable area/buildingId/floorId replace editable values; returns 200 RoomResponse |
| POST /api/v1/properties/{propertyId}/rooms/{roomId}/deactivate | Required reason and version; available to inactive; returns 200 RoomResponse |
| POST /api/v1/properties/{propertyId}/rooms/{roomId}/reactivate | Required reason and version; inactive to available under active ancestors; returns 200 RoomResponse |

Mutations require contextual `property.manage` at the route Property before Application validation.
The Serializable transaction refreshes that authorization and loads the Room using both route IDs.
A Room from another Property never changes the authorization context, even if the actor manages both. Room code and Property
identity never appear as editable update-body fields. Omitted nullable fields clear their values. Location
changes stay within Property and validate the entire selected branch. All updates require active
selected ancestors, including edits to inactive Rooms. No occupant count or status setter is accepted.
Current rent is a proposal for new Contracts; updates have no Contract-history mutation path.

Lifecycle reasons are trimmed, required, at most 500 characters and contain no control characters.
Pending/occupied and repeated lifecycle transitions are rejected. Downstream dependency checks
remain owned by their future modules; these states are never produced by MG-01 commands.

Explicit stale versions, including no-op updates, return version-free concurrency conflicts and one
minimized denial. Successful no-op updates retain the current version and existing empty-change
success-audit convention. Other writes return the committed xmin version.

## Scoped reads and availability

`GET /api/v1/properties/{propertyId}/rooms` requires contextual `property.read` at the route
Property and returns `PageResponse<RoomReadResponse>`. Missing/hidden Properties return 404;
visible Properties lacking the capability return 403. An authorized Property with no matches
returns an empty page. It accepts the filters below; propertyId is supplied only by the route.

All Room operations require explicit Property context. The flat `/api/v1/rooms` collection
and item routes are removed, including GET. Owner users also select a Property; there is no
cross-Property Room discovery API. A query-string Property ID cannot replace the route context.

`GET /api/v1/properties/{propertyId}/rooms/{roomId}` returns `RoomReadResponse` after Property authorization; missing/mismatched Rooms return 404.
Property authorization precedes field validation; Room relationship checks follow validation.
Flat POST and item routes are removed, without compatibility aliases. Consumers must use the selected
Property in the route; frontend context checks never replace authoritative backend authorization.
Reads do not append denial audits. The read response contains every RoomResponse field plus
`propertyCode`, `propertyName`, nullable `buildingCode`, `buildingName`, `floorCode`, `floorName`,
and `currentOccupantCount`. The count is a number every time: the Occupancies with status `active`
under Contracts of this Room, never edited by hand and never taken from the Contract members
(BR-OCC-014). Planned, ended and cancelled stays are not counted, so a Room with a Contract waiting
for move-in counts 0. The Contract history of a Room is the Contract search with `roomId`
([Contract API contract](../contracts/contract-contract.md)); Meters collections are absent and
unavailable, not authoritative empty lists.

List filters: buildingId, floorId, typeLabel, status, search, availableOnly, independentOnly, page and
pageSize. Apply capability-aware scope before all filters/counts/pages. Location IDs filter
independently; valid but unknown, hidden or inconsistent combinations yield no matches. Empty
UUIDs/invalid values return field errors; malformed binding shapes use the safe generic 400 contract.
Type filtering is exact, trimmed and case-sensitive. Search is a trimmed uppercase contains match
against normalized Room code. Status accepts all four canonical values. Filters combine with AND;
availableOnly=true selects exactly available Rooms, and contradictory status filters yield no rows.

`independentOnly` is an optional boolean, default false. True selects exactly Rooms with both
`BuildingId IS NULL` and `FloorId IS NULL` in SQL before counts and pagination. Omission/false
adds no location restriction. True combined with either location ID returns
`400 validation_failed` with field `IndependentOnly`; malformed booleans use the existing safe
binding-error contract. Other filters continue to combine with AND. There is no legacy mode.

Pagination follows the [shared convention](../pagination.md): defaults 1/20, maximum size 100,
validated offsets, filtered totalCount and stable normalized Property code/Room code/Room ID ordering.
No-tracking SQL projections preserve optional locations and integer VND amounts. Count and page
reads do not promise a single database snapshot.

## Failures, transaction and audit

Follow the [shared Problem Details contract](../api-error-contract.md): invalid fields/shapes use
`400 validation_failed`; missing contextual capability uses `403 forbidden`; missing, hidden or
mismatched ancestors use `404 resource_not_found`; Property-wide duplicate code uses
`409 duplicate_resource`; inactive ancestors use `409 lifecycle_conflict`. Field errors use the
Application property names, such as `Capacity` and `CurrentRentalAmount`. JSON binding failures
return safe generic 400 responses without exception details; an unknown member is one of them,
so a misspelled optional member is never ignored. Authorization precedes Application
validation; framework binding may reject malformed JSON before the MediatR pipeline.

Creation refreshes access and resolves the selected persisted branch inside one Serializable
`MutationProfile.Properties` attempt. The Room and one `room.create`/`Room` success audit commit
atomically. The audit contains authoritative Property/Room IDs and minimized Code/Status changes.
An audit or save failure rolls back the Room and success audit.

Named `UX_Rooms_PropertyId_NormalizedCode` violations use internal denial reason
`room.duplicate_code`. Scope, missing-target and inactive-parent rejections preserve the existing
minimized denial policy. Invalid fields do not create denied events. Explicit Room stale guards use internal reason
`room.concurrency_conflict`; invalid Room transitions use `room.lifecycle_conflict`. Technical concurrency returns
neutral `409 concurrency_conflict`, omits `currentVersion`, and adds no fabricated denial.

Updates audit only changed type, area, rent, capacity and location IDs. Rent values and business
reasons require current property.manage visibility; other Room details require property.read.
Code/Status retain the existing safe audit-reader visibility. Lifecycle success includes a required
reason and resource-code reference; the database lifecycle snapshot check also covers Room actions.
Room writes and their success audits commit atomically; post-save or audit failures roll back both.

## Parent lifecycle integration

Property, Building and Floor deactivation reject any descendant Room whose status is not
`inactive`; this includes `available`, `pending_move_in` and `occupied`. Inactive Rooms permit
bottom-up hierarchy closure. Existing capability, reason, version and audit contracts remain in force.
Serializable creation/deactivation transactions protect the invariant under races.

See [creation evidence](../../evidence/stage-2/checkpoint-2.6-room-evidence.md),
[mutation evidence](../../evidence/stage-2/checkpoint-2.7-room-evidence.md),
[read evidence](../../evidence/stage-2/checkpoint-2.8-room-evidence.md),
[release evidence](../../evidence/stage-2/checkpoint-2.9-release-evidence.md) and the
[traceability ledger](../../implementation/traceability/stage-2-traceability-checklist.md).

## Paired-location deployment

`RequirePairedRoomLocation` replaces the old one-directional location check with
`CK_Rooms_LocationPair`: `("BuildingId" IS NULL) = ("FloorId" IS NULL)`. Composite foreign keys,
indexes, restrictive deletes and `xmin` remain unchanged. The forward migration has no data
cleanup; incompatible rows cause failure. Down restores the former check without rebuilding data.

Development acceptance uses disposable PostgreSQL data migrated through the existing history.
Restarting AppHost's persistent container does not reset data; any reset is a separate targeted
maintenance operation. Keep Development migration/seed ownership and production deployment-owned
schema application unchanged, following the [migration runbook](../../operations/database-migrations.md).

Older writers sending building-only values must change before using this backend. Frontend
independent-room browsing must use a backend exposing `independentOnly` in runtime OpenAPI;
older backends may ignore an unknown query parameter. Frontend changes and deployed acceptance
are outside this backend increment. See [verification evidence](../../evidence/stage-2/paired-room-location-evidence.md).
