# Stage 2 executable traceability checklist

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | complete |
| Owner | Properties / acceptance |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-30 (paired Room location and independent filtering; current evidence linked separately) |

## Property context correction — 2026-10-21

The original checkpoint evidence below records its dated baseline. The subsequent route/authorization
revision is tracked separately in [correction evidence](../../evidence/stage-2/room-property-context-correction-evidence.md).

- [x] Nested Room routes and OpenAPI/creation schema acceptance.
- [x] Selected-Property mismatch rejection and minimized audit acceptance.
- [x] Nested list authorization acceptance (cross-Property discovery subsequently removed).
- [x] Full suites, formatting, model drift and documentation verification — 898 tests passed across six projects; two explicit benchmarks excluded.

## Property-only Room listing refinement — 2026-10-21

All Room operations now require explicit route Property context, including Owner collection reads.
Flat GET discovery and its unused query/helper are removed. Previous results above are historical
for their tested revision; [correction evidence](../../evidence/stage-2/room-property-context-correction-evidence.md)
records separate results for this refinement.

- [x] Removed flat GET in OpenAPI and HTTP, with nested filter/paging/scope regression verification — 343 Application unit, 73 Web and 353 PostgreSQL Application functional tests passed.

## Completion summary

The original 2026-10-20 baseline has all **104 Stage 2 executable rows** checked. The four shared-execution supplement rows below
are also checked. Final checkpoint totals:

| Checkpoint | Verified rows | Status |
| --- | ---: | --- |
| 2.7 — Room update and lifecycle | 10 / 10 | Complete |
| 2.8 — scoped Room reads and availability | 9 / 9 | Complete |
| 2.9 — local backend release acceptance | 12 / 12 | Complete |

The checklist review matched the saved six-suite TRX results to the
[release evidence](../../evidence/stage-2/checkpoint-2.9-release-evidence.md): **892 passed, zero
failures**. That baseline review did not rerun application tests; the 2026-10-21 correction has separate current execution evidence above. Two explicit large-volume benchmark cases,
frontend/deployment acceptance and the downstream-module clauses in section 12 remain excluded.

> Authorization amendment (2026-09-29): [DEC-074 property authorization plan](../../integration/access/property-authorization.md) is current for contextual Role/grant resolution, editable shared/local mappings, delegation, public access contracts and reset. Conflicting global staff unions/property-ID-only writes below are historical checkpoint evidence. Existing deferred business/hierarchy work remains deferred.


C2 changes conflict response enrichment and explicit stale/duplicate audit behavior under the
[shared execution decision](../decisions/shared-mutation-execution.md). Its focused
[evidence](../../evidence/platform/shared-mutation-c2-evidence.md) supplements historical checkpoint
results without closing Room or cross-module acceptance at that time. C3 adds
[Users/Access PostgreSQL evidence](../../evidence/platform/shared-mutation-c3-evidence.md).
The [C4 compatibility review](../../evidence/platform/shared-mutation-c4-evidence.md) preserves
input/success revisions while documenting version-free conflict responses and neutral technical
contention. [C5 acceptance](../../evidence/platform/shared-mutation-c5-evidence.md) reran the
required unit/Web suites plus 237 Application and 13 Infrastructure PostgreSQL test bodies.
The executable supplement below does not close any Stage 2 release or Room row.

| Done | Execution contract | Tests and dated evidence |
| --- | --- | --- |
| [x] | Optional generic error version remains serializable; absent values remain absent over HTTP. | `ResultTests`, `ApplicationErrorsTests`, `ResultProblemDetailsTests`, `ProblemDetailsContractTests`; C4 evidence |
| [x] | Property/hierarchy stale writes return version-free conflicts and one minimized denial; successful versions match persisted state. | `SharedPropertyMutationTests`, `PropertyResultTransactionTests`; C2/C3 PostgreSQL evidence |
| [x] | Users/Access raw concurrency is immediate and unaudited; serialization/deadlock permits three total attempts with neutral exhaustion. | `UserAccountHandlerTests`, `MutationExecutorTests`, `AccessFailurePersistenceTests`, `UserMutationPersistenceTests`; C3 evidence |
| [x] | Users/Access stale revisions omit currentVersion and retain explicit denial policy. | `UserAccountTests`, `AccessOutcomeContractTests`; C3 PostgreSQL evidence |

## 1. How to use this checklist

This is the test inventory locked by Checkpoint 2.0. Each row is an executable behavior that must
be implemented in the named checkpoint using the production path. A row is checked only after the
test exists and passes in its assigned project. PostgreSQL constraints, migrations, transactions,
and `xmin` behavior are never accepted from an in-memory provider.

Legend: `[x]` verified with checkpoint evidence; `[ ]` planned or partially verified; `AF` = Application functional test;
`II` = Infrastructure integration test; `WU` = Web functional test; `DU/AU/IU` = Domain,
Application, or Infrastructure unit test.

## 2. Checkpoint 2.0 — Stage 1 entry gate

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-20-01` | Solution | Build completes with zero warnings/errors. | Stage 1 exit gate; P1 DoD |
| [x] | `S2-20-02` | DU/AU/IU/WU | All non-container suites pass. | Stage 1 exit gate; P1 DoD |
| [x] | `S2-20-03` | AF | Empty Aspire PostgreSQL database reaches every committed migration and has no model drift. | Migration gate; `DEC-072` |
| [x] | `S2-20-04` | AF | Web restart preserves data and seed remains idempotent. | Migration gate; Stage 1 exit gate |
| [x] | `S2-20-05` | AF | Reset removes application data but preserves migration history. | Migration gate |
| [x] | `S2-20-06` | AF | Audit success/rollback/denial/append-only behaviors execute on PostgreSQL. | `REQ-AUDIT-001`–`REQ-AUDIT-004`, `REQ-AUDIT-008`; `BR-AUDIT-001`–`BR-AUDIT-002`, `BR-AUDIT-006`; `WF-AUDIT-001` |
| [x] | `S2-20-07` | II | Npgsql connects, applies latest migration twice, and the second apply is a no-op. | Migration gate; P1 DoD |

## 3. Checkpoint 2.1 — CreateProperty vertical slice

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-21-01` | DU | Property uses GUID v7, preserves trimmed display code, computes uppercase normalized code, and starts active. | `REQ-PROP-001`; `BR-PROP-001`; `WF-PROP-001`; `AC-MG01-001` |
| [x] | `S2-21-02` | DU/AU | Required code/name, field limits, empty-after-trim, and control characters are rejected by the correct field. | `REQ-PROP-001`; `WF-PROP-001`; `AC-MG01-003`; `S2-D02`–`S2-D03` |
| [x] | `S2-21-03` | AF | Global actor creates Property through HTTP and receives `201` with ID, display code, `active`, and nonzero version. | `REQ-PROP-001`; `WF-PROP-001`; `AC-MG01-001`; `S2-D08`–`S2-D11` |
| [x] | `S2-21-04` | AF | Missing `property.create` is denied before the handler and creates no Property. | `REQ-PERM-004`, `REQ-PERM-006`; `BR-PERM-002`, `BR-PERM-009`; `WF-AUTH-001` |
| [x] | `S2-21-05` | AF | Actor with `property.create` but without protected-Owner global scope is denied. | `REQ-PERM-004`; `BR-USER-003`; `BR-PERM-001`, `BR-PERM-011`; `WF-AUTH-001`; `S2-D11` |
| [x] | `S2-21-06` | AF | Concurrent codes differing only by case/outer whitespace produce one Property and one stable duplicate `409`. | `BR-PROP-001`; `WF-PROP-001`; `AC-MG01-003`; `S2-D01`–`S2-D03` |
| [x] | `S2-21-07` | II | Property table has named code uniqueness/status checks and `xmin` row-version mapping. | `BR-PROP-001`; `S2-D08`; P1 DoD database invariant |
| [x] | `S2-21-08` | AF | Successful creation and Property-bound audit commit atomically with authoritative non-null Property ID and safe resource snapshot. | `REQ-AUDIT-001`–`REQ-AUDIT-003`; `BR-AUDIT-001`, `BR-AUDIT-007`; `WF-AUDIT-001` |
| [x] | `S2-21-09` | AF | Forced audit/save failure rolls back Property and leaves no false success audit; denied creation audit contains no submitted payload. | `REQ-AUDIT-008`; `BR-AUDIT-001`–`BR-AUDIT-002`, `BR-AUDIT-006`; `WF-AUDIT-001`; `AC-MG06-006` |
| [x] | `S2-21-10` | WU | `/api/v1/properties` route, request/response schema, `201`, authorization, and ProblemDetails metadata appear in OpenAPI. | `WF-PROP-001`; `S2-D09`; P1 DoD API contract |

## 4. Checkpoint 2.2 — persisted PropertyScope and assignment

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-22-01` | II | `UserPropertyScope` has restrictive user/Property foreign keys and unique `(UserId, PropertyId)` storage. | `REQ-PERM-004`; `BR-USER-003`, `BR-PERM-001`; `DEC-053` |
| [x] | `S2-22-02` | IU/AF | Active protected Owner resolves global scope without explicit Property rows. | `BR-USER-003`; `BR-PERM-011`; `AC-MG06-003`; `DEC-053`, `DEC-070` |
| [x] | `S2-22-03` | AF | Non-global user resolves exactly the union of active assigned Property IDs across multiple Properties. | `REQ-PERM-004`, `REQ-PERM-012`; `BR-PERM-001`, `BR-PERM-012`; `AC-MG06-001` |
| [x] | `S2-22-04` | AF | Inactive assignment removes access from new requests without deleting assignment history. | `REQ-PERM-004`; `BR-PERM-014`; `WF-AUTH-001`; `AC-MG06-001` |
| [x] | `S2-22-05` | AF | Multiple-role capability union never adds a Property ID. | `REQ-PERM-012`; `BR-PERM-012`; `AC-MG06-003`; `DEC-072` |
| [x] | `S2-22-06` | AF | Scope assignment requires `access.users.manage`; `access.roles.manage` alone is insufficient. | `REQ-PERM-004`, `REQ-PERM-006`; `BR-PERM-002`; `WF-PERM-001`; `S2-D12` |
| [x] | `S2-22-07` | AF | Non-global actor cannot assign a Property outside their own authoritative scope. | `REQ-PERM-004`, `REQ-PERM-007`; `BR-PERM-001`, `BR-PERM-004`; `WF-PERM-001` |
| [x] | `S2-22-08` | AF | Newly assigned Property must exist and be active; missing/out-of-scope targets do not disclose existence. | `REQ-PERM-004`; `BR-PERM-006`, `BR-PERM-010`; `WF-PERM-001` |
| [x] | `S2-22-09` | AF | Reassignment reactivates the existing row and removal deactivates it; neither inserts duplicates nor hard-deletes history. | `BR-PERM-014`; `WF-PERM-001`; `DEC-053` |
| [x] | `S2-22-10` | AF | User cannot change their own scope, and protected Owner behavior preserves the global-scope invariant. | `BR-USER-004`–`BR-USER-005`; `REQ-PERM-011`; `AC-MG06-003` |
| [x] | `S2-22-11` | AF | Successful scope change rotates the target security stamp and existing bearer access is rejected. | `REQ-PERM-010`; `BR-PERM-013`; `WF-PERM-001`; `AC-MG06-003`; `DEC-072` |
| [x] | `S2-22-12` | AF | Scope change plus audit is atomic; forced failure restores the previous active set. | `REQ-AUDIT-001`–`REQ-AUDIT-003`; `BR-AUDIT-001`; `WF-AUDIT-001` |
| [x] | `S2-22-13` | AF | Denied scope change records stable minimized before/after IDs without secrets or submitted entity graphs. | `REQ-AUDIT-008`; `BR-AUDIT-002`, `BR-AUDIT-006`; `AC-MG06-006` |
| [x] | `S2-22-14` | WU | Bounded `PUT /api/v1/users/{id}/property-scope` is mapped; unrelated User CRUD is absent. | `WF-PERM-001`; `S2-D09`, `S2-D12` |

## 5. Checkpoint 2.3 — scoped Property reads and updates

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-23-01` | AF | Owner sees all Properties; assigned Manager/Cashier and custom-equivalent role see only assigned Properties. | `REQ-PROP-005`; `REQ-PERM-004`–`REQ-PERM-005`; `AC-MG06-001` |
| [x] | `S2-23-02` | AF | Scope is applied before Property search, status filter, total count, sort, and pagination. | `REQ-PROP-005`, `REQ-PERM-005`; `BR-PERM-003`; `AC-MG06-001` |
| [x] | `S2-23-03` | AF | Missing and out-of-scope Property detail share the same `404` contract. | `REQ-PERM-004`; `BR-PERM-010`; `WF-AUTH-001`; `AC-MG06-001` |
| [x] | `S2-23-04` | AF | Assigned Manager with `property.manage` updates allowed fields inside scope; Cashier/read-only actor cannot. | `REQ-PROP-001`; `REQ-PERM-004`; `WF-PROP-001`; `AC-MG06-001` |
| [x] | `S2-23-05` | AU/AF | Update rejects code mutation, invalid fields, and omitted/stale version. | `REQ-PROP-001`; `BR-PROP-001`; `WF-PROP-001`; `S2-D08`, `S2-D13` |
| [x] | `S2-23-06` | AF | Stale Property version returns `409 concurrency_conflict` without `currentVersion`, writes one minimized stale denial, and does not overwrite newer values. | `WF-PROP-001`; P1 DoD concurrency; `S2-D08` |
| [x] | `S2-23-07` | AF | Successful update returns the refreshed version and commits one minimized Property-bound audit. | `REQ-AUDIT-001`–`REQ-AUDIT-003`; `BR-AUDIT-001`; `WF-AUDIT-001` |
| [x] | `S2-23-08` | AF | Failed/denied update leaves business state unchanged and does not create a success audit. | `REQ-AUDIT-008`; `BR-AUDIT-001`–`BR-AUDIT-002`; `WF-AUDIT-001` |

## 6. Checkpoint 2.4 — Property lifecycle

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-24-01` | DU | Property permits only active-to-inactive and inactive-to-active transitions. | `REQ-PROP-004`; `BR-PROP-007`; `DEC-023` |
| [x] | `S2-24-02` | AU | Lifecycle request requires a nonblank reason within the locked limit and a version. | `REQ-AUDIT-003`; `BR-AUDIT-005`; `S2-D08`, `S2-D14` |
| [x] | `S2-24-03` | AF | Deactivate/reactivate requires `property.create`, global scope, and target visibility. | `REQ-PERM-004`; `BR-PERM-001`–`BR-PERM-002`; `WF-AUTH-001`; `S2-D11` |
| [x] | `S2-24-04` | AF | Property with any active Building, Floor, or Room cannot be deactivated. | `REQ-PROP-004`; `BR-PROP-006`; `DEC-023` |
| [x] | `S2-24-05` | AF | Serializable parent-deactivation versus child-creation race has one valid winner and stable conflict for the loser. | `BR-PROP-005`–`BR-PROP-006`; P1 DoD concurrency |
| [x] | `S2-24-06` | AF | Stale lifecycle version returns `409` and leaves status unchanged. | `REQ-PROP-004`; `S2-D08`; P1 DoD concurrency |
| [x] | `S2-24-07` | AF | Successful transition and reason/resource snapshot audit commit atomically. | `REQ-AUDIT-001`–`REQ-AUDIT-003`; `BR-AUDIT-001`, `BR-AUDIT-005`, `BR-AUDIT-007` |
| [x] | `S2-24-08` | AF | Dependency/scope denial rolls back, records only a safe denied audit, and never records success. | `REQ-AUDIT-008`; `BR-AUDIT-002`, `BR-AUDIT-006`; `WF-AUDIT-001` |
| [x] | `S2-24-09` | WU | Explicit deactivate/reactivate endpoints exist and no Property DELETE endpoint is mapped. | `REQ-PROP-004`; `BR-PROP-007`; `DEC-023`; `S2-D10` |

`S2-24-04`, `S2-24-05` and `S2-24-08` now include Room descendant, coordinated creation race and
minimized denial evidence from [checkpoint 2.6](../../evidence/stage-2/checkpoint-2.6-room-evidence.md).
Earlier Building/Floor and scope/rollback coverage was rerun with the full PostgreSQL suite;
[checkpoint 2.5 evidence](../../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md) remains historical.

## 7. Checkpoint 2.5 — Building and Floor hierarchy slices

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-25-01` | DU | Building and Floor normalize codes, validate required fields, start active, and enforce valid lifecycle transitions. | `REQ-PROP-001`–`REQ-PROP-004`; `BR-PROP-002`; `WF-PROP-001` |
| [x] | `S2-25-02` | AF | Scoped Manager creates/reads/updates Building under an active authoritative Property. | `REQ-PROP-002`, `REQ-PROP-005`; `BR-PROP-005`; `WF-PROP-001`; `AC-MG01-002` |
| [x] | `S2-25-03` | AF | Building code duplicate within one Property conflicts; the same code in another Property succeeds. | `BR-PROP-002`; `WF-PROP-001`; `AC-MG01-002` |
| [x] | `S2-25-04` | AF/II | Missing, inactive, or cross-scope Property prevents Building creation; restrictive/composite database keys reject bypass. | `REQ-PROP-003`; `REQ-PERM-007`; `BR-PROP-005`; `BR-PERM-004`; `AC-MG01-002` |
| [x] | `S2-25-05` | AF | Building stale update/lifecycle version returns `409` without a lost update. | `REQ-PROP-004`; `S2-D08`; P1 DoD concurrency |
| [x] | `S2-25-06` | AF | Active descendant blocks Building deactivation and inactive parent blocks reactivation. | `BR-PROP-005`–`BR-PROP-006`; `DEC-023` |
| [x] | `S2-25-07` | AF | Scoped Manager creates/reads/updates Floor under an active authoritative Building and Property. | `REQ-PROP-002`–`REQ-PROP-005`; `WF-PROP-001`; `AC-MG01-002` |
| [x] | `S2-25-08` | AF | Floor code duplicate within one Building conflicts; the same code in another Building succeeds. | `BR-PROP-002`; `WF-PROP-001`; `AC-MG01-002` |
| [x] | `S2-25-09` | AF/II | Floor without Building or with cross-Property/cross-Building parents is rejected by Application and composite database constraints. | `REQ-PROP-003`; `BR-PROP-003`; `AC-MG01-002` |
| [x] | `S2-25-10` | AF | Missing capability and out-of-scope Building/Floor operations are denied without existence disclosure. | `REQ-PERM-004`, `REQ-PERM-006`; `BR-PERM-009`–`BR-PERM-010`; `AC-MG06-001` |
| [x] | `S2-25-11` | AF | Floor stale version, active-descendant deactivation, and inactive-parent reactivation guards are enforced. | `REQ-PROP-004`; `BR-PROP-005`–`BR-PROP-006`; `DEC-023`; `S2-D08` |
| [x] | `S2-25-12` | AF | Every hierarchy mutation writes one atomic audit with authoritative Property ID; rollback/denial writes no false success. | `REQ-AUDIT-001`–`REQ-AUDIT-003`, `REQ-AUDIT-008`; `BR-AUDIT-001`–`BR-AUDIT-002` |
| [x] | `S2-25-13` | WU | Nested lowercase plural routes and explicit lifecycle actions exist; Building/Floor DELETE routes do not. | `REQ-PROP-002`, `REQ-PROP-004`; `DEC-023`; `S2-D09`–`S2-D10` |

Checkpoint 2.5 historical execution is recorded in [hierarchy evidence](../../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md).
`S2-25-06` and `S2-25-11` now include direct/nested Room descendant guards; existing version and
inactive-parent scenarios were rerun. See [checkpoint 2.6 evidence](../../evidence/stage-2/checkpoint-2.6-room-evidence.md).
Hierarchy creation/deactivation races use coordinated real PostgreSQL transactions.

## 8. Checkpoint 2.6 — CreateRoom vertical slice

The 2026-10-30 [DEC-021 amendment](../../../../BHMS_Specifications/00-foundation/decision-log.md#approved-amendment--2026-10-30-paired-room-location)
supersedes building-only locations. The executable descriptions below reflect the current rule;
the original checkpoint evidence remains historical. Current verification and the migration/filter
test mappings are recorded in [paired-location evidence](../../evidence/stage-2/paired-room-location-evidence.md).

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-26-01` | DU | Money rejects negative/non-VND input; area is optional positive decimal; capacity is at least one. | `REQ-ROOM-002`; `BR-ROOM-002`–`BR-ROOM-004`; `AC-MG01-003`; `S2-D05`–`S2-D06` |
| [x] | `S2-26-02` | DU | Room validates code/type limits and may start only `available` or `inactive`. | `REQ-ROOM-001`–`REQ-ROOM-004`; `BR-ROOM-012`; `WF-ROOM-001` |
| [x] | `S2-26-03` | AF | Room can be created directly under an active Property. | `REQ-PROP-002`; `REQ-ROOM-001`; `WF-ROOM-001`; `AC-MG01-001` |
| [x] | `S2-26-04` | DU/AU/AF | Building-only creation is rejected with FloorId validation; Building and Floor are selected together. | `REQ-PROP-002`–`REQ-PROP-003`; `REQ-ROOM-001`; `AC-MG01-002`; DEC-021 amendment |
| [x] | `S2-26-05` | AF | Room can be created under an active matching Property/Building/Floor branch. | `REQ-PROP-003`; `REQ-ROOM-001`; `AC-MG01-002` |
| [x] | `S2-26-06` | AF/II | Either half-pair and cross-Property/cross-Building branches are rejected by Application and PostgreSQL. | `REQ-PROP-003`; `BR-PROP-003`; `REQ-PERM-007`; `BR-PERM-004`; `AC-MG01-002` |
| [x] | `S2-26-07` | AF | Any inactive selected ancestor prevents creation of an available Room. | `BR-PROP-005`; `WF-ROOM-001` |
| [x] | `S2-26-08` | AF | Property-wide duplicate Room code conflicts even when the Rooms are in different Buildings. | `BR-ROOM-001`; `WF-ROOM-001`; `AC-MG01-003`; `DEC-022` |
| [x] | `S2-26-09` | AF | Invalid capacity, rent, area, type, or code returns field errors and creates no partial data. | `REQ-ROOM-002`; `BR-ROOM-002`–`BR-ROOM-004`; `AC-MG01-003` |
| [x] | `S2-26-10` | AF | Missing `property.manage` or out-of-scope parent is denied without leaking the hierarchy. | `REQ-PERM-004`, `REQ-PERM-006`; `BR-PERM-009`–`BR-PERM-010`; `AC-MG06-001` |
| [x] | `S2-26-11` | II | Room named checks, Property-wide uniqueness, composite hierarchy foreign keys, filter indexes, restrictive deletes, and `xmin` are present. | `REQ-PROP-003`; `BR-ROOM-001`–`BR-ROOM-004`; `S2-D08` |
| [x] | `S2-26-12` | AF | CreateRoom returns current version and commits one authoritative Property-bound audit; forced audit failure rolls back Room. | `REQ-AUDIT-001`–`REQ-AUDIT-003`; `BR-AUDIT-001`, `BR-AUDIT-007`; `WF-AUDIT-001` |

Checkpoint 2.6 execution and test mappings are recorded in
[Room evidence](../../evidence/stage-2/checkpoint-2.6-room-evidence.md). All selected ancestors are
required active for both initial Room states. Checkpoint 2.8 now delivers Room GET/search and
the availability-search clause of `AC-MG01-001`.

## 9. Checkpoint 2.7 — Room update and lifecycle

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-27-01` | DU/AU | Update accepts only type, area, current rent, capacity, allowed location IDs, and version; it has no code, occupant count, or arbitrary status setter. | `REQ-ROOM-003`; `BR-ROOM-005`, `BR-ROOM-012`; `WF-ROOM-002`; `S2-D13` |
| [x] | `S2-27-02` | AF | Current-rent update changes only the Room proposal boundary and exposes no Contract-history mutation. | `REQ-ROOM-003`; `BR-ROOM-006`; `AC-MG01-004` |
| [x] | `S2-27-03` | AF | Invalid capacity/area/rent/type returns field errors and does not partially update Room. | `REQ-ROOM-002`–`REQ-ROOM-003`; `BR-ROOM-002`–`BR-ROOM-004`; `AC-MG01-003` |
| [x] | `S2-27-04` | AF | Same-Property relocation validates the whole authoritative branch; cross-Property or inactive-parent relocation fails. | `REQ-PROP-003`; `BR-PROP-003`–`BR-PROP-005`; `REQ-PERM-007`; `WF-ROOM-002` |
| [x] | `S2-27-05` | DU/AF | Available Room can deactivate and inactive Room can reactivate only beneath active hierarchy. | `REQ-ROOM-006`; `BR-ROOM-011`–`BR-ROOM-012`; `WF-ROOM-003`; `AC-MG01-006` |
| [x] | `S2-27-06` | DU | Pending/occupied and every unsupported Room transition are rejected by the MG-01 state contract. | `REQ-ROOM-004`–`REQ-ROOM-006`; `BR-ROOM-008`–`BR-ROOM-012`; `AC-MG01-005`–`AC-MG01-006` |
| [x] | `S2-27-07` | AF | Stale update/deactivate/reactivate version returns `409` with no lost update. | `WF-ROOM-002`–`WF-ROOM-003`; `S2-D08`; P1 DoD concurrency |
| [x] | `S2-27-08` | AF | Missing capability/out-of-scope Room update or lifecycle request returns non-disclosing denial. | `REQ-PERM-004`; `BR-PERM-009`–`BR-PERM-010`; `AC-MG06-001` |
| [x] | `S2-27-09` | AF | Successful mutation audits changed fields/reason/resource code atomically; failure/denial leaves no false success audit. | `REQ-AUDIT-001`–`REQ-AUDIT-003`, `REQ-AUDIT-008`; `BR-AUDIT-001`–`BR-AUDIT-002`, `BR-AUDIT-005`–`BR-AUDIT-007` |
| [x] | `S2-27-10` | WU | Room update and explicit lifecycle routes are mapped; no DELETE or generic status endpoint exists. | `REQ-ROOM-003`, `REQ-ROOM-006`; `BR-ROOM-012`; `S2-D10` |

Execution and test mappings: [dated evidence](../../evidence/stage-2/checkpoint-2.7-room-evidence.md).

## 10. Checkpoint 2.8 — scoped Room search, detail, and availability

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-28-01` | AF | Owner can read any explicitly selected Property; assigned Manager/Cashier/custom-equivalent actors can read only authorized selected Properties. | `REQ-ROOM-008`; `REQ-PERM-004`–`REQ-PERM-005`; `AC-MG06-001` |
| [x] | `S2-28-02` | AF | Scope applies before Room filter, normalized search, total count, stable sort, and pagination. | `REQ-ROOM-008`; `BR-PERM-003`; `WF-ROOM-004`; `AC-MG06-001` |
| [x] | `S2-28-03` | AU/AF/WU | Required Property context combines with Building/Floor/type/status/code filters; independentOnly defaults false and true rejects location IDs. | `REQ-ROOM-008`; `WF-ROOM-004`; DEC-021 amendment |
| [x] | `S2-28-04` | AF | Stable normalized Property/Room code plus ID ordering prevents duplicates/omissions across pages. | `REQ-ROOM-008`; `WF-ROOM-004`; `S2-D16` |
| [x] | `S2-28-05` | AF | `availableOnly` returns exactly canonical `available` Rooms; inactive/pending/occupied are excluded. | `REQ-ROOM-004`–`REQ-ROOM-005`; `BR-ROOM-008`–`BR-ROOM-010`; `AC-MG01-005`–`AC-MG01-006` |
| [x] | `S2-28-06` | AF | Independent and Floor Rooms project correct nullable locations; independentOnly filters before total counts and multi-page results. | `REQ-PROP-002`–`REQ-PROP-003`; `REQ-ROOM-001`; `AC-MG01-001`–`AC-MG01-002` |
| [x] | `S2-28-07` | AF | Missing and out-of-scope Room detail share `404`; list/count reveal no out-of-scope existence. | `REQ-PERM-005`; `BR-PERM-003`, `BR-PERM-010`; `AC-MG06-001` |
| [x] | `S2-28-08` | AF | Invalid filters/page bounds return field errors; maximum page size is enforced. | `WF-ROOM-004`; `S2-D16` |
| [x] | `S2-28-09` | AF | SQL projection is no-tracking and represents occupant count/Occupants/Contracts/Meters as unavailable, not fabricated values. | `REQ-ROOM-007`, `REQ-ROOM-009`; `BR-ROOM-005`; `S2-D15` |

Execution and test mappings: [dated evidence](../../evidence/stage-2/checkpoint-2.8-room-evidence.md).

## 11. Checkpoint 2.9 — Stage 2 integration and release gate

| Done | Test ID | Project | Executable behavior | Trace |
|---|---|---|---|---|
| [x] | `S2-29-01` | AF/II | All Stage 2 migrations apply to an empty database and upgrade the Stage 1 schema without data loss. | `DEC-072`; P1 DoD migration gate |
| [x] | `S2-29-02` | AF | Web restart against persisted Stage 2 data preserves business rows, scopes, versions, and seed idempotency. | P1 DoD migration gate |
| [x] | `S2-29-03` | AF | Concurrent normalized duplicate creation has one winner and stable duplicate conflict. | `BR-PROP-001`, `BR-PROP-002`, `BR-ROOM-001`; `AC-MG01-003` |
| [x] | `S2-29-04` | AF | Concurrent stale-version writes never silently overwrite the winning value. | `WF-ROOM-002`; P1 DoD concurrency |
| [x] | `S2-29-05` | AF | Parent-deactivation/child-creation race preserves the active-descendant invariant. | `BR-PROP-005`–`BR-PROP-006`; `DEC-023` |
| [x] | `S2-29-06` | AF | Concurrent scope change and business request uses a fresh actor snapshot and cannot commit stale authority. | `REQ-PERM-010`; `BR-PERM-013`; `WF-AUTH-001`; `DEC-072` |
| [x] | `S2-29-07` | WU/AF | OpenAPI and ProblemDetails expose the locked routes/status/error/version contracts without persistence entities. | P1 DoD API contract; `S2-D08`–`S2-D10` |
| [x] | `S2-29-08` | AF | Audit can be queried by authoritative Property/resource/action while applying viewer PropertyScope. | `REQ-AUDIT-002`, `REQ-AUDIT-006`–`REQ-AUDIT-007`; `BR-PERM-007`; `WF-AUDIT-002` |
| [x] | `S2-29-09` | AU/WU | Logs, traces, errors, and audit do not contain credentials, submitted bodies, or sensitive proof values. | `REQ-PRIVACY-006`; `REQ-AUDIT-008`; `BR-AUDIT-006`; `AC-MG06-006` |
| [x] | `S2-29-10` | WU/AF | Liveness remains process-only and readiness reflects PostgreSQL health with Stage 2 registered. | Stage 1 health contract; P1 DoD |
| [x] | `S2-29-11` | Solution | Build, every test project, EF pending-model check, migration SQL review, `git diff --check`, and worktree review pass. | P1 DoD |
| [x] | `S2-29-12` | Documentation | Stage 2-owned portions of `AC-MG01-001`–`AC-MG01-006` and `AC-MG06-001` are linked to passing tests; downstream-owned clauses remain explicitly deferred. | `AC-MG01-001`–`AC-MG01-006`; `AC-MG06-001` |

Execution and test mappings: [dated evidence](../../evidence/stage-2/checkpoint-2.9-release-evidence.md).

## 12. Explicitly deferred evidence

These are not unchecked Stage 2 failures and must not be simulated with placeholder tables:

- Contract price snapshot comparison in `AC-MG01-004` belongs to MG-03.
- Production `pending_move_in`/`occupied` transitions and Contract eligibility in `AC-MG01-005`
  belong to MG-02/MG-03; Stage 2 proves only the Room transition contract and query behavior.
- Active Contract/current Occupancy dependency proof in `AC-MG01-006` belongs to MG-02/MG-03;
  Stage 2 proves available-to-inactive behavior and rejection contracts for downstream-owned states.
- Contract and Invoice portions of `AC-MG06-001` belong to their owning stages; Stage 2 proves
  Property/Room scope using the same authoritative resolver.
