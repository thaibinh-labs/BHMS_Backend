# Stage 2 implementation plan — remaining Room delivery

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | active |
| Owner | Properties / backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

## Outcome and current boundary

Stage 2 covers MG-01 Property/Building/Floor/Room and the contextual authorization/audit seams
required by that slice. Property, Building, and Floor are implemented. Room, Room-dependent
descendant/race tests, and the full Stage 2 release gate remain unfinished.

The [original plan](../../archive/history/stage-2-implementation-plan.md) preserves completed
checkpoint descriptions and older proposals. They are historical, not current contracts.
Use the [current hierarchy contract](../../integration/properties/hierarchy-contract.md),
[DEC-074 access contract](../../integration/access/property-authorization.md),
[approved technical decisions](../decisions/stage-2-entry-gate-and-decisions.md), and the
[executable traceability checklist](../traceability/stage-2-traceability-checklist.md).

## Authority and locked implementation boundaries

Business authority remains the accepted MG-01/MG-06 specifications and approved decision log in
BHMS_Specifications. The existing S2 decisions govern Room's planned representation and field
limits; they do not establish released Room endpoints. DEC-074 supersedes legacy global staff
role unions and property-ID-only access writes. Current Application outcomes are typed Results;
Web owns transport contracts and Problem Details, following the result-handling contributor guide.

Room implementation must retain separate aggregates and authoritative Property ancestry, immutable
display/normalized codes, GUID v7 IDs, xmin optimistic concurrency, no DELETE, and named database
constraints. Proposed Room Building/Floor references are nullable, with Floor requiring Building
and composite relationships preventing cross-Property/branch links. Availability derives from
canonical Room state. MG-02 occupant counts and later Contract/Meter projections are unavailable
until their modules exist; do not fabricate zeros or authoritative empty collections.

## Delivery status

| Checkpoint | Recorded state |
| --- | --- |
| 2.0–2.3 | Completed for recorded checkpoint scope; evidence and traceability retained |
| 2.4 | Property lifecycle implemented; full Room-descendant/race acceptance remains open |
| 2.5 | Building/Floor implemented; Room-dependent acceptance remains open |
| 2.6–2.8 | Room implementation remains planned |
| 2.9 | Full Stage 2 integration/release gate remains open |

## Remaining checkpoints

### Checkpoint 2.6 — `CreateRoom` vertical slice

Trace: `REQ-ROOM-001`, `REQ-ROOM-002`, `REQ-ROOM-004`, `BR-ROOM-001`–`BR-ROOM-004`,
`WF-ROOM-001`, `AC-MG01-001`–`AC-MG01-003`.

Deliverables:

1. Add Room, `RoomStatus`, Money, optional area, and valid semantic transition methods to Domain.
2. Add domain tests for capacity, rent, area, initial available/inactive states, and forbidden
   transitions.
3. Add Room configuration with Property-wide code uniqueness, composite hierarchy FKs, checks,
   filter indexes, restrictive delete behavior, and `xmin`.
4. Add CreateRoom command/validator/handler/endpoint with scoped parent resolution and one atomic
   save/audit.
5. Test direct-to-Property, Building-only, Floor hierarchy, mismatched branches, inactive ancestors,
   duplicate Room code across Buildings, invalid commercial data, rollback, and audit Property ID.

Exit: `AC-MG01-001`–`AC-MG01-003` are fully executable through production paths.

### Checkpoint 2.7 — Room update and lifecycle

Trace: `REQ-ROOM-003`, `REQ-ROOM-006`, `BR-ROOM-005`–`BR-ROOM-007`, `BR-ROOM-011`–
`BR-ROOM-012`, `WF-ROOM-002`, `WF-ROOM-003`, Stage 2 portion of `AC-MG01-004` and
`AC-MG01-006`.

Deliverables:

1. Add update command for type label, area, current rent, capacity, and permitted same-Property
   location changes.
2. Never accept current occupant count or arbitrary status in an update DTO.
3. Add explicit deactivate/reactivate commands with required reason, hierarchy checks, and version.
4. Keep Property identity immutable. Permit branch relocation only while Stage 2 has no downstream
   history; add the MG-03 history guard when that source becomes real.
5. Add tests for price update semantics, invalid capacity/area/rent, parent inactivity, legal and
   illegal state transitions, stale version, audit changes, and absence of DELETE/status setters.

Exit: Room commercial updates and MG-01-owned lifecycle transitions are safe and auditable.

### Checkpoint 2.8 — Scoped Room search, detail, and availability

Trace: `REQ-ROOM-005`, `REQ-ROOM-008`, `REQ-ROOM-009`, `BR-ROOM-008`–`BR-ROOM-010`,
`WF-ROOM-004`, Stage 2 portion of `AC-MG01-005`–`AC-MG01-006`, and `P1-SUP-04`.

Deliverables:

1. Add scoped Room list/detail SQL projections.
2. Add combined filters, normalized code search, bounded pagination, stable sorting, and
   `availableOnly`.
3. Derive availability only from canonical Room status.
4. Represent Occupants, Contract history, Meters, and occupant count as unavailable extension data;
   do not create empty authoritative collections or persisted counters.
5. Test scope-before-count/page, filter combinations, stable paging, available/inactive behavior,
   direct Property rooms, nested rooms, and out-of-scope non-disclosure.

Exit: MG-01 search is usable by Owner and assigned staff with the required contextual capabilities,
without leaking counts or resource existence. Role names alone do not establish authorization.

### Checkpoint 2.9 — Stage 2 integration and release gate

Deliverables:

1. Execute the [Stage 2 traceability checklist](../traceability/stage-2-traceability-checklist.md).
2. Apply all migrations to an empty PostgreSQL database and an upgraded Stage 1 database.
3. Restart Web against persisted Stage 2 data.
4. Run concurrent duplicate, stale-version, parent-deactivation/child-creation, and scope-change
   scenarios.
5. Verify OpenAPI/ProblemDetails, audit queryability by Property ID, log redaction, and health.
6. Run solution build, all test projects, EF pending-model check, migration script review,
   `git diff --check`, and worktree review.
7. Update strategy/backlog/traceability with exact verified evidence. Do not mark downstream-
   dependent acceptance scenarios complete early.

Exit: all Stage 2-owned acceptance evidence is green on real PostgreSQL and all explicitly deferred
evidence is linked to its consuming stage.


## Acceptance and verification

- Keep existing checkbox states in the traceability checklist. Close a row only after its real
  production path and assigned test body execute successfully.
- Implement pure Room state/invariant unit tests; HTTP/schema tests; real PostgreSQL constraints,
  migration, scope, transaction/audit rollback, concurrency, and parent/child-race tests.
- Revisit the explicitly deferred S2-24/S2-25 acceptance when Room is present. A successful build
  or unrelated all-suite run cannot close a missing Room scenario.
- Follow the testing strategy and reviewed migration lifecycle. Record environment blockers,
  benchmarks, and deployment acceptance separately.

Do not extend this plan into Tenant, Contract, Meter, billing, reporting, Bed, reservations,
maintenance, checkout, transfers, or inventory. Their specifications remain independent inputs
for later delivery. This documentation migration does not implement any Room behavior.
