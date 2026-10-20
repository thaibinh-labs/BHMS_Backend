# Room creation API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Properties / Web and Application |
| Authority | [MG-01 specification](../../../../BHMS_Specifications/01-domain/property-room-specification.md); [Stage 2 decisions](../../implementation/decisions/stage-2-entry-gate-and-decisions.md) |
| Last reviewed | 2026-10-20 (checkpoint 2.6 implementation; execution results recorded separately) |

## Route and payload

`POST /api/v1/rooms` authenticates and requires contextual `property.manage` under
[DEC-074](../access/property-authorization.md). Web owns
[CreateRoomRequest and RoomResponse](../../../src/Web/Contracts/RoomContracts.cs).

| Request field | Contract |
| --- | --- |
| propertyId | Required UUID selecting the Property; resolved against persisted access and ancestry |
| buildingId / floorId | Optional UUIDs; Floor requires Building; every selected ancestor must match the branch |
| code | Required trimmed display code, 1–32 characters, no controls; uppercase normalized uniqueness within Property |
| typeLabel | Required trimmed label, 1–100 characters, no controls |
| area | Optional positive decimal, at most two decimal places, maximum 99,999,999.99 |
| currentRentalAmount | Required integer VND amount, 0 through Int64.MaxValue |
| capacity | Required integer, at least 1 |
| status | Required canonical `available` or `inactive`; no other initial state |

All selected ancestors must be active for either initial status, following `WF-ROOM-001`.
Building and Floor are optional, so Property-only and Building-only rooms are supported.
Request IDs select resources; they never prove authorization or branch ownership.

Success returns `201 Created`, `Location: /api/v1/rooms/{id}`, and the fields `id`, `propertyId`,
`buildingId`, `floorId`, `code`, `typeLabel`, `area`, `currentRentalAmount`, `capacity`, `status`,
and persisted `uint version`. Nullable location/area fields remain null. Version uses PostgreSQL
`xmin`. Availability derives from canonical status; no occupant count or downstream collections
are fabricated.

Room GET/list/search, PUT, deactivate/reactivate and DELETE routes are absent. The Location
identifies the resource; its detail GET is deferred to checkpoint 2.8. Downstream Contract,
Occupancy and Meter behavior remains outside this slice.

## Failures, transaction and audit

Follow the [shared Problem Details contract](../api-error-contract.md): invalid fields/shapes use
`400 validation_failed`; missing contextual capability uses `403 forbidden`; missing, hidden or
mismatched ancestors use `404 resource_not_found`; Property-wide duplicate code uses
`409 duplicate_resource`; inactive ancestors use `409 lifecycle_conflict`. Field errors use the
Application property names, such as `Capacity` and `CurrentRentalAmount`. JSON binding failures
return safe generic 400 responses without exception details. Authorization precedes Application
validation; framework binding may reject malformed JSON before the MediatR pipeline.

Creation refreshes access and resolves the selected persisted branch inside one Serializable
`MutationProfile.Properties` attempt. The Room and one `room.create`/`Room` success audit commit
atomically. The audit contains authoritative Property/Room IDs and minimized Code/Status changes.
An audit or save failure rolls back the Room and success audit.

Named `UX_Rooms_PropertyId_NormalizedCode` violations use internal denial reason
`room.duplicate_code`. Scope, missing-target and inactive-parent rejections preserve the existing
minimized denial policy. Invalid fields do not create denied events. Technical concurrency returns
neutral `409 concurrency_conflict`, omits `currentVersion`, and adds no fabricated denial.

## Parent lifecycle integration

Property, Building and Floor deactivation reject any descendant Room whose status is not
`inactive`; this includes `available`, `pending_move_in` and `occupied`. Inactive Rooms permit
bottom-up hierarchy closure. Existing capability, reason, version and audit contracts remain in force.
Serializable creation/deactivation transactions protect the invariant under races.

See [checkpoint 2.6 evidence](../../evidence/stage-2/checkpoint-2.6-room-evidence.md) and the
[traceability ledger](../../implementation/traceability/stage-2-traceability-checklist.md).
