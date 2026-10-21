# Stage 2 delivery plan — complete

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Properties / backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-20 (checkpoints 2.7–2.9 implemented and local backend acceptance verified) |

## Outcome and current boundary

Stage 2 covers MG-01 Property/Building/Floor/Room and the contextual authorization/audit seams
required by that slice. Property, Building, Floor, Room creation and Room-dependent parent
descendant/race protections are implemented. Room update/lifecycle/read delivery and local Stage 2 backend release acceptance are complete.
Frontend, deployment and explicit benchmarks remain outside this acceptance.

The [original plan](../../archive/history/stage-2-implementation-plan.md) preserves completed
checkpoint descriptions and older proposals. They are historical, not current contracts.
Use the [current hierarchy contract](../../integration/properties/hierarchy-contract.md),
[DEC-074 access contract](../../integration/access/property-authorization.md),
[approved technical decisions](../../implementation/decisions/stage-2-entry-gate-and-decisions.md), and the
[executable traceability checklist](../../implementation/traceability/stage-2-traceability-checklist.md).

## Authority and locked implementation boundaries

Business authority remains the accepted MG-01/MG-06 specifications and approved decision log in
BHMS_Specifications. The existing S2 decisions govern Room's representation and field limits;
the [Room creation contract](../../integration/properties/room-contract.md) defines delivered POST
behavior. Room update, lifecycle and read endpoints are now delivered. DEC-074 supersedes legacy global staff
role unions and property-ID-only access writes. Current Application outcomes are typed Results;
Web owns transport contracts and Problem Details, following the result-handling contributor guide.

Room implementation must retain separate aggregates and authoritative Property ancestry, immutable
display/normalized codes, GUID v7 IDs, xmin optimistic concurrency, no DELETE, and named database
constraints. Room Building/Floor references are nullable, with Floor requiring Building
and composite relationships preventing cross-Property/branch links. Availability derives from
canonical Room state. MG-02 occupant counts and later Contract/Meter projections are unavailable
until their modules exist; do not fabricate zeros or authoritative empty collections.

## Delivery status

| Checkpoint | Recorded state |
| --- | --- |
| 2.0–2.3 | Completed for recorded checkpoint scope; evidence and traceability retained |
| 2.4–2.5 | Hierarchy implemented; Room-dependent protection delivered with checkpoint 2.6 |
| 2.6 | Room creation implemented; acceptance recorded in checkpoint evidence and traceability |
| 2.7–2.8 | Room updates/lifecycle and scoped reads implemented and verified |
| 2.9 | Stage 2-owned local backend release acceptance complete; downstream exclusions retained |

## Completed checkpoints

### Checkpoint 2.6 — `CreateRoom` vertical slice — implemented

Trace: `REQ-ROOM-001`, `REQ-ROOM-002`, `REQ-ROOM-004`, `BR-ROOM-001`–`BR-ROOM-004`,
`WF-ROOM-001`, `AC-MG01-001`–`AC-MG01-003`.

Delivered Domain/persistence, scoped POST creation, atomic audit and Room-dependent parent
protections. See the [Room contract](../../integration/properties/room-contract.md) and
[checkpoint 2.6 evidence](../../evidence/stage-2/checkpoint-2.6-room-evidence.md).

Exit: creation clauses of `AC-MG01-001` and the hierarchy/validation behaviors of
`AC-MG01-002`–`AC-MG01-003` execute through production paths. Checkpoint 2.8 now verifies the availability-search
clause of `AC-MG01-001`; checkpoint 2.6 itself introduced no Room GET.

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

1. Execute the [Stage 2 traceability checklist](../../implementation/traceability/stage-2-traceability-checklist.md).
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
- Room-dependent S2-24/S2-25 acceptance is linked to checkpoint 2.6 tests and evidence. A successful
  build or unrelated all-suite run cannot close a missing scenario.
- Follow the testing strategy and reviewed migration lifecycle. Record environment blockers,
  benchmarks, and deployment acceptance separately.

Do not extend this plan into Tenant, Contract, Meter, billing, reporting, Bed, reservations,
maintenance, checkout, transfers, or inventory. Their specifications remain independent inputs
for later delivery. Dated evidence records implementation and local verification; completion does not certify deployment.

## Completion evidence

- [Checkpoint 2.7 mutations](../../evidence/stage-2/checkpoint-2.7-room-evidence.md)
- [Checkpoint 2.8 reads](../../evidence/stage-2/checkpoint-2.8-room-evidence.md)
- [Checkpoint 2.9 release acceptance](../../evidence/stage-2/checkpoint-2.9-release-evidence.md)

Contract snapshot comparison, live Occupancy/Contract dependency checks and production
pending/occupied transitions remain with MG-02/MG-03. Stage 2 does not fabricate those facts.
