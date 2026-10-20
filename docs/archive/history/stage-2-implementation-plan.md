# Stage 2 implementation plan — MG-01 Property/Room and MG-06 PropertyScope

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../implementation/plans/stage-2-implementation-plan.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

> Authorization amendment (2026-09-29): [DEC-074 property authorization plan](../../integration/access/property-authorization.md) is current for contextual Role/grant resolution, editable shared/local mappings, delegation, public access contracts and reset. Conflicting global staff unions/property-ID-only writes below are historical checkpoint evidence. Existing deferred business/hierarchy work remains deferred.


## 1. Outcome and boundary

Stage 2 delivers the first production business module on top of the Stage 1 platform:

- MG-01 `Property`, optional `Building`/`Floor`, and `Room` management;
- persisted MG-06 `UserPropertyScope` and server-side resource authorization;
- property-bound audit records with an authoritative Property ID;
- PostgreSQL uniqueness, hierarchy, lifecycle, and optimistic-concurrency protection;
- scoped Property/Room queries and availability search.

Stage 2 does **not** implement Tenant/Occupancy, Contract/Deposit, Meter/Service, billing, reports,
Bed, reservation, maintenance, formal checkout, room transfer, or asset inventory. It must expose
stable seams for later modules without creating placeholder entities or fake data for them.

Source-of-truth inputs:

- `BHMS_Specifications/01-domain/property-room-specification.md`;
- `BHMS_Specifications/01-domain/user-permission-audit-specification.md`;
- `BHMS_Specifications/00-foundation/decision-log.md`, especially `DEC-021`–`DEC-024`,
  `DEC-053`–`DEC-058`, and `DEC-070`–`DEC-072`;
- `BHMS_Specifications/00-foundation/traceability-matrix.md`;
- `docs/implementation/plans/backend-implementation-strategy.md`, Stage 2 and the vertical-slice Definition of Done.

## 2. Baseline at Stage 2 entry and entry gate

At the Stage 2 entry gate, the repository had the required platform pieces, but no business entity
or persisted PropertyScope yet:

- GUID v7 domain and Identity keys are established;
- stable `property.create`, `property.read`, and `property.manage` capabilities already exist;
- `AuthorizationBehaviour` enforces capabilities, while `IPropertyScopeResolver` is only a contract;
- `AuditEvent` supports atomic success and isolated denied writes, but its Property ID is currently
  nullable for platform events;
- `ConflictException` already maps duplicate, lifecycle, and concurrency conflicts to stable HTTP
  `409` codes;
- `IApplicationDbContext` currently exposes only `SaveChangesAsync` and no business `DbSet`s;
- the database model contains Identity, role/capability, and audit tables only.

Before Checkpoint 2.1, complete the Stage 1 platform exit gate from a clean PostgreSQL database.
Do not treat the local non-container baseline as a substitute for migration, restart, audit-trigger,
or PostgreSQL concurrency evidence.

Required entry evidence:

1. Solution build and all non-container tests pass.
2. Application functional and Infrastructure integration tests pass with healthy Aspire/PostgreSQL.
3. All current migrations apply to an empty database and survive application restart.
4. EF reports no pending model changes.
5. The worktree is clean, or unrelated user changes are identified and preserved.

## 3. Decisions to record before schema work

These are technical/API decisions not fully fixed by the business specification. Record them in a
small Stage 2 decision note or amend the strategy before implementation.

### 3.1. Recommended defaults

| Decision | Recommended Stage 2 choice | Reason |
|---|---|---|
| Management scope in P1 | One installation/database is one management scope | P1 excludes SaaS tenancy, so `Property.Code` can be globally unique in this database |
| Code normalization | Trim and uppercase invariant for comparison; preserve the display code | Makes case-insensitive uniqueness deterministic in Application and PostgreSQL |
| IDs | GUID v7 primary keys | Matches the current repository convention |
| Money | `long` VND amount in a small `Money` value object; reject other currencies in P1 | Avoids floating-point money and preserves the future currency boundary |
| Area | Nullable decimal with explicit precision; value must be positive when present | Matches optional positive area without floating-point drift |
| Room type | Required/lightweight label on Room, not a standalone lifecycle entity | The specification explicitly defers an independent RoomType lifecycle |
| Concurrency contract | Explicit `uint Version` in update/lifecycle requests and responses, mapped to PostgreSQL `xmin` with `IsRowVersion()` | Uses the platform's planned optimistic-concurrency mechanism |
| API prefix | Choose either current `/api/...` style or `/api/v1/...` once, before the first endpoint | The strategy proposes versioning, while existing Identity routes currently use `/api/Users` |
| Delete behavior | No DELETE endpoints; use explicit deactivate/reactivate commands | Required by `DEC-023` and history preservation rules |

### 3.2. Authorization bootstrap rule

`CreateProperty` is the one Stage 2 command that cannot be scoped to an existing Property. The
recommended rule is:

- require `property.create`;
- require global management scope, resolved from the active protected Owner assignment;
- after creation, audit against the newly generated authoritative Property ID;
- do not trust or accept a client-supplied scope claim.

All other MG-01 commands require both their capability and membership in the authoritative persisted
PropertyScope. This keeps authorization capability-based while preserving the specification's rule
that only the protected Owner profile has global scope in P1.

If the product must allow a non-global custom role to create a Property, decide explicitly whether
creation atomically grants that Property to the creator. Do not silently create an inaccessible
Property.

### 3.3. Spec ambiguity to resolve

Use `access.users.manage` for per-user PropertyScope assignment because the capability table defines
that key as managing user role/scope. Keep `access.roles.manage` for role definitions and role-to-
capability mappings. This resolves the broader wording in `WF-PERM-001` without authorizing by role
name.

Treat business codes as stable after creation unless the product explicitly approves code changes.
Names, descriptions, address, display order, type label, area, capacity, and current price remain
editable subject to lifecycle and history rules.

## 4. Target model and database protection

### 4.1. Domain aggregates

Use separate aggregate roots linked by IDs rather than one large object graph:

| Aggregate | Required data | Mutable behavior owned in Stage 2 |
|---|---|---|
| `Property` | ID, code/normalized code, name, optional address/description, status, version, audit metadata | Update details, deactivate/reactivate |
| `Building` | ID, Property ID, code/normalized code, name, status, version, audit metadata | Update details, deactivate/reactivate |
| `Floor` | ID, Property ID, Building ID, code/normalized code, name, optional display order, status, version, audit metadata | Update details, deactivate/reactivate |
| `Room` | ID, Property ID, optional Building/Floor IDs, code/normalized code, type label, optional area, current rent, capacity, status, version, audit metadata | Update commercial/location data, deactivate/reactivate, contract-owned state transitions |

`availability` is derived from `Room.Status == Available`; do not persist a second flag.
`current_occupant_count` is owned by MG-02 and must not be persisted or reported as zero in Stage 2.
Room detail should represent that projection as unavailable/null until MG-02 exists.

Domain methods should own pure invariants and valid state transitions. Cross-aggregate facts such as
active descendants and authoritative parent relationships belong in Application orchestration and
database constraints.

### 4.2. Hierarchy representation

Store `PropertyId` on Building, Floor, and Room. Store `BuildingId` on Floor. Store nullable
`BuildingId` and `FloorId` on Room.

Use composite alternate keys and foreign keys so PostgreSQL rejects cross-branch relationships:

- Building alternate key: `(PropertyId, Id)`;
- Floor alternate keys: `(PropertyId, BuildingId, Id)` and its code uniqueness key;
- Room `(PropertyId, BuildingId)` references the selected Building when present;
- Room `(PropertyId, BuildingId, FloorId)` references the selected Floor when present;
- a check constraint requires `BuildingId` whenever `FloorId` is present.

This prevents “Floor from Property B attached to Room in Property A” even if Application validation
is bypassed. All hierarchy foreign keys use restrictive delete behavior.

### 4.3. Required indexes and checks

Create named constraints so database errors can be mapped deterministically:

- unique Property normalized code;
- unique Building normalized code within Property;
- unique Floor normalized code within Building;
- unique Room normalized code within Property, regardless of Building;
- capacity `>= 1`;
- rental amount `>= 0`;
- area is null or `> 0`;
- allowed canonical status values;
- Room Floor requires Building;
- indexes supporting scope joins and Room filters on Property, Building, Floor, normalized type, and
  status.

Application validation produces field-level `400` errors. Named PostgreSQL constraints remain the
last defense against races and map duplicate/lifecycle races to stable `409` responses.

### 4.4. Optimistic concurrency

Map a `uint Version` property on every mutable MG-01 aggregate using Npgsql `IsRowVersion()`.

- create/read responses return the current version;
- update/deactivate/reactivate commands require the version last read by the client;
- handlers set the original version before saving;
- `DbUpdateConcurrencyException` maps to `ConflictKind.Concurrency` and includes the current version
  when the scoped resource can still be read;
- stale clients never overwrite newer values;
- do not add a generic UnitOfWork, distributed lock, or automatic business retry loop.

For check-then-write operations such as parent deactivation versus concurrent child creation, use a
serializable transaction. Classify PostgreSQL serialization/unique failures in an Infrastructure
adapter and translate them at the use-case boundary. A retry, if later justified, must rerun the
entire transaction and refresh the actor access snapshot on every attempt.

## 5. Authorization and audit runtime flow

```text
HTTP request
  -> authenticate active user
  -> MediatR capability gate
  -> begin use-case transaction when check-then-write is required
  -> reload actor capability snapshot and authoritative PropertyScope
  -> load the resource through a scope-constrained query
  -> validate hierarchy and lifecycle
  -> mutate aggregate(s)
  -> stage Property-bound AuditEvent with authoritative Property ID
  -> SaveChanges once
  -> commit
  -> return ID, canonical status, and new version
```

The handler-level access refresh is deliberate: the pipeline is a coarse early denial, while the
transactional check prevents a role/scope change between pipeline authorization and commit.

Resource visibility rules:

- collection queries apply scope before search, filtering, count, sort, or pagination;
- direct resource queries include scope in the database predicate;
- an out-of-scope resource and a missing resource both return `404` to avoid existence disclosure;
- a request that lacks the capability returns `403` before the handler;
- Property IDs for child resources are derived from database relationships, never trusted from body
  fields for authorization.

### 5.1. `UserPropertyScope` persistence

Add an active/inactive association between `ApplicationUser` and `Property` with a unique
`(UserId, PropertyId)` key, restrictive foreign keys, and assignment metadata. Reassignment
reactivates the existing record rather than inserting a duplicate; removal deactivates it rather
than deleting historical identity.

Implement `IPropertyScopeResolver` as follows:

- active protected Owner assignment -> `HasGlobalAccess = true`;
- otherwise -> active assigned Property IDs only;
- capability union never adds Property IDs;
- inactive assignment removes access to new requests;
- an inactive Property can remain visible by explicit status to an assigned user so history is not
  hidden merely because the Property stopped operating.

Add `SetUserPropertyScopes` to the existing access service/application boundary:

- actor requires `access.users.manage`;
- actor cannot assign Properties outside their own scope unless global;
- assigned Properties must exist and be active when newly assigned;
- the target protected Owner does not need explicit assignments;
- scope changes rotate the target user's security stamp;
- the successful change and denied attempts are audited with stable reason codes;
- the operation is atomic and preserves previous assignment rows.

### 5.2. Business audit extension

Add stable audit actions and resource types for create, update, deactivate, and reactivate operations
on Property, Building, Floor, and Room. Every successful MG-01 mutation must include its authoritative
Property ID and commit in the same transaction as the mutation.

Before lifecycle endpoints, close the current audit-contract gap for required deactivation reasons:

- keep machine-readable denial `ReasonCode` separate;
- add an optional minimized business reason field for successful lifecycle actions;
- add a stable resource code/reference snapshot so an inactive historical record remains
  understandable;
- do not serialize request DTOs or arbitrary entity graphs into audit data.

Scope/lifecycle denials use the isolated denied-audit path after rollback. Field-shape validation
that fails before authoritative resource resolution remains a normal `400` and must not log the
submitted payload.

## 6. API and read-model contract

Use lowercase plural resource routes under the prefix selected in Section 3. The examples below use
`/api/v1` only as a placeholder until that decision is recorded.

| Operation | Method and route | Capability | Scope rule |
|---|---|---|---|
| Create Property | `POST /api/v1/properties` | `property.create` | Global management scope |
| List/detail Property | `GET /api/v1/properties`, `GET /api/v1/properties/{id}` | `property.read` | Scope applied in query |
| Update Property | `PUT /api/v1/properties/{id}` | `property.manage` | Target Property in scope |
| Deactivate/reactivate Property | `POST /api/v1/properties/{id}/deactivate\|reactivate` | `property.create` | Global plus target visibility |
| Manage Buildings | Routes nested under Property | `property.manage` | Parent Property in scope |
| Manage Floors | Routes nested under Building | `property.manage` | Authoritative Building Property in scope |
| Create/list Rooms | `POST/GET /api/v1/rooms` | manage/read | Body/filter Property constrained by scope |
| Room detail/update | `GET/PUT /api/v1/rooms/{id}` | read/manage | Authoritative Room Property in scope |
| Room lifecycle | `POST /api/v1/rooms/{id}/deactivate\|reactivate` | `property.manage` | Authoritative Room Property in scope |
| Availability | `GET /api/v1/rooms?availableOnly=true...` | `property.read` | Scope before every filter/count/page |
| Assign user scope | `PUT /api/v1/users/{id}/property-scope` | `access.users.manage` | Assigned set constrained by actor scope |

Command results return business identity, display code, canonical status, and current version.
Create returns `201`; successful update/lifecycle returns `200`; no command returns an EF entity.

Room list supports:

- bounded page size and stable ordering by normalized Property/Room code plus ID;
- normalized contains search for Room code;
- combined Property, Building, Floor, type-label, status, and availability filters;
- scope before filters and before total count;
- DTO projection in SQL with `AsNoTracking()`.

## 7. Checkpoint sequence

Each checkpoint is a reviewable commit and follows red test -> smallest implementation -> focused
verification -> diff review. Do not create all entities first and endpoints later.

### Checkpoint 2.0 — Entry gate and decisions — Completed 2026-09-05

Evidence and locked decisions: [`stage-2-entry-gate-and-decisions.md`](../../implementation/decisions/stage-2-entry-gate-and-decisions.md).
Executable test inventory: [`stage-2-traceability-checklist.md`](../../implementation/traceability/stage-2-traceability-checklist.md).

Deliverables:

1. Run and record the Stage 1 clean-database platform gate.
2. Record the decisions in Section 3, including API prefix, normalization, technical field limits,
   and the CreateProperty global-scope rule.
3. Create a Stage 2 traceability checklist mapping every planned test to requirement/rule/acceptance
   IDs.

Exit: met. The Stage 1 gate is green (75 tests), EF reports no model drift, and no open decision can
change the first migration or public request/response shape.

### Checkpoint 2.1 — `CreateProperty` vertical slice — Completed 2026-09-06

Trace: `REQ-PROP-001`, `BR-PROP-001`, `BR-PROP-007`, `WF-PROP-001`, foundation of
`AC-MG01-001`.

Deliverables:

1. Add `Property`, status, code normalization, and value validation to Domain.
2. Add Domain unit tests before persistence code.
3. Extend `IApplicationDbContext` with `Properties` and configure PostgreSQL table, indexes, checks,
   audit metadata, and `xmin` version.
4. Add the first business migration; review generated SQL and constraint names.
5. Add `CreateProperty` command, validator, handler, result DTO, capability attribute, transactional
   actor refresh, and successful/denied audit.
6. Add the endpoint and OpenAPI metadata.
7. Add PostgreSQL functional tests for success, normalized duplicate race, invalid fields, missing
   capability, non-global creator, audit atomicity, and response version.

Exit: met. An authorized global actor can create and retrieve the persisted business identity;
normalized duplicate creation returns stable `409`; successful Property-bound audit has the
authoritative non-null Property ID; all 10 Checkpoint 2.1 traceability checks are green.

### Checkpoint 2.2 — Persisted PropertyScope and assignment — Completed 2026-09-28

Trace: `REQ-PERM-004`–`REQ-PERM-006`, `REQ-PERM-010`, `REQ-PERM-012`, `BR-PERM-001`–
`BR-PERM-004`, `WF-PERM-001`, `WF-AUTH-001`, MG-06 portion of `AC-MG06-001`.

Deliverables:

1. Add `UserPropertyScope`, configuration, migration, and `DbSet` on the concrete context.
2. Implement `IPropertyScopeResolver` and register it in Infrastructure.
3. Add scope assignment to `IAccessService`/`AccessService`, including self-change, grant-beyond-
   scope, inactive Property, protected Owner, security-stamp rotation, and audit rules.
4. Add the bounded assignment endpoint; do not expand into unrelated User profile CRUD.
5. Extend functional-test helpers to create assigned Manager/Cashier/custom-role actors.
6. Test global Owner scope, multi-Property assignment, inactive assignment, multiple-role union not
   expanding scope, stale bearer invalidation, atomic rollback, and denied-audit minimization.

Exit: PropertyScope is server-resolved, persisted, mutable through one authorized use case, and has
positive/negative PostgreSQL evidence.

Evidence: all 14 Checkpoint 2.2 traceability rows are green, including restrictive PostgreSQL
storage, active protected-Owner global resolution, multi-Property history-preserving assignment,
capability-versus-scope separation, bearer invalidation, atomic rollback, minimized denial audit,
and the bounded assignment route.

### Checkpoint 2.3 — Scoped Property reads and updates — Completed 2026-09-28

Trace: `REQ-PROP-001`, `REQ-PROP-005`, `BR-PROP-001`, `WF-PROP-001`, `AC-MG01-001`,
MG-06 scope portion of `AC-MG06-001`.

Deliverables:

1. Add scoped Property list/detail queries and DTO projections.
2. Add update command with immutable code unless Section 3 records a different decision.
3. Apply the original `xmin` value and return the refreshed version.
4. Add tests proving scope-before-filter/count, out-of-scope `404`, Cashier read, Manager update only
   inside scope, successful audit, stale-client `409`, and no lost update.

Exit: Owner, assigned Manager, and assigned Cashier see only their correct read model; updates cannot
cross scope or silently overwrite concurrent changes.

Evidence: all eight Checkpoint 2.3 traceability rows are green. Scope is applied before search,
status, count, ordering, and pagination; detail and mutation queries are non-disclosing; immutable
code/update validation, refreshed `xmin`, stale-write conflict, atomic audit, and rollback paths have
focused executable coverage.

### Checkpoint 2.4 — Property lifecycle — Current-schema implementation completed 2026-09-28

Trace: `REQ-PROP-004`, `BR-PROP-005`–`BR-PROP-007`, `DEC-023`.

Deliverables:

1. Add explicit deactivate/reactivate domain behavior and reason-bearing commands.
2. Require global scope plus `property.create` for top-level lifecycle actions.
3. Reject deactivation while any active Building, Floor, or Room exists.
4. Use a serializable transaction to protect the descendant check from concurrent child creation.
5. Add lifecycle, concurrency, rollback, reason, and audit tests.

Implementation dependency: Checkpoints 2.5 and 2.6 introduce the Building, Floor, and Room tables
that the active-descendant guard must query. The Property lifecycle endpoint, domain transition,
version check, transaction boundary, and audit contract can be implemented here, but descendant
blocking and the parent/child race cannot be verified before those tables and child creation paths
exist. Keep `S2-24-04`, `S2-24-05`, and the dependency-denial portion of `S2-24-08` open until their
consuming hierarchy checkpoints provide that production evidence; do not represent a missing child
table as a completed dependency check.

Current-schema exit: domain transitions, reason/version validation, global authorization,
optimistic concurrency, lifecycle audit reason/resource snapshots, rollback, safe scope denial, and
the no-DELETE route contract are executable. The full checkpoint exit remains open only for active
descendant and parent/child race evidence owned by Checkpoints 2.5/2.6.

### Checkpoint 2.5 — Building and Floor hierarchy slices — Implemented 2026-10-02; Room evidence deferred

Trace: `REQ-PROP-002`–`REQ-PROP-005`, `BR-PROP-002`–`BR-PROP-007`, `AC-MG01-002` setup.

Implement Building first, then Floor, each as an end-to-end sub-commit:

1. Domain model and lifecycle unit tests.
2. EF configuration, named uniqueness/check constraints, restrictive foreign keys, and migration.
3. Create/update/deactivate/reactivate commands with scoped authoritative parent loading.
4. Scoped hierarchy list/detail projections.
5. Audit action/resource coverage and optimistic concurrency.
6. PostgreSQL tests for duplicate codes, inactive parent, cross-Property/cross-Building branch,
   active descendants, stale versions, and out-of-scope access.

Exit: optional hierarchy works without becoming mandatory for Room, and invalid branches are
rejected by both Application and PostgreSQL.

Evidence: [Checkpoint 2.5 hierarchy evidence](../../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md).
Building and Floor now have nested scoped CRUD/lifecycle routes, contextual DEC-074 access,
serializable ancestor/descendant checks, xmin concurrency, atomic audit, and separate forward migrations.
Property deactivation checks active Buildings and Floors; Building deactivation checks active Floors.
Coordinated Property/Building and Building/Floor races have one valid winner and a stable concurrency conflict.

Current-schema delivery is complete. `S2-25-06` and `S2-25-11` remain partially verified because
Room descendants do not exist yet. `S2-24-04`, `S2-24-05`, and `S2-24-08` retain their Room-dependent
portions for Checkpoint 2.6; no missing child table is treated as a completed dependency check.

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

Exit: MG-01 search is usable by Owner, assigned Manager, and assigned Cashier without leaking counts
or resource existence.

### Checkpoint 2.9 — Stage 2 integration and release gate

Deliverables:

1. Execute the traceability matrix in Section 8.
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

## 8. Acceptance and traceability matrix

The existing strategy says all `AC-MG01-001`–`AC-MG01-006` must pass at the Stage 2 exit. Three
scenarios contain facts owned by later modules, so implementing them fully in Stage 2 would either
expand scope or require fake persistence. Amend the exit gate to distinguish MG-01 evidence from
cross-module evidence.

| Acceptance | Stage 2 evidence | Deferred evidence |
|---|---|---|
| `AC-MG01-001` | Full: create active Property, direct Room, and availability query | None |
| `AC-MG01-002` | Full: Building/Floor Room and cross-branch rejection | None |
| `AC-MG01-003` | Full: Property-wide duplicate Room code and field validation with no partial data | None |
| `AC-MG01-004` | Room current-rent update and immutable-history boundary documented/tested | Contract price snapshot persistence comparison when MG-03 exists |
| `AC-MG01-005` | Domain state-transition contract and availability exclusion for every status | Production Contract activation and actual move-in flow in MG-02/MG-03 |
| `AC-MG01-006` | Full available -> inactive behavior; domain rejection for pending/occupied; status-filter query | Active Contract/current Occupancy dependency proof when MG-02/MG-03 exists |
| `AC-MG06-001` | Property and Room reads/commands for Owner, assigned Manager, custom equivalent role, and out-of-scope denial | Contract/Invoice portions in their owning stages |

Do not add Contract, Occupancy, or Meter tables merely to make Stage 2 test names appear green.

## 9. Test placement

| Project | Stage 2 responsibility |
|---|---|
| `Domain.UnitTests` | Value normalization, money/area/capacity rules, aggregate behavior, state transitions |
| `Application.UnitTests` | Validators, scope predicates/policies, request authorization metadata, conflict translation where pure |
| `Application.FunctionalTests` | Real PostgreSQL migrations, constraints, scope filtering, transactions, audit atomicity, concurrency, HTTP business flows |
| `Infrastructure.UnitTests` | Scope resolver/classifier configuration that can be tested without PostgreSQL |
| `Infrastructure.IntegrationTests` | Npgsql mapping, `xmin`, named constraint classification, direct adapter/database behavior |
| `Web.FunctionalTests` | Database-independent route metadata and ProblemDetails conventions; avoid duplicating PostgreSQL business tests here |

Every mutation needs at least:

- authorized success;
- missing capability;
- out-of-scope target when applicable;
- invalid field/domain state;
- database constraint race where applicable;
- stale version where mutable;
- successful audit in the same transaction;
- rollback without false success audit;
- safe denied audit for sensitive authorization/lifecycle denial.

## 10. File-level implementation map

Expected additions, adjusted per vertical slice rather than created all at once:

```text
src/Domain/Properties/
  Property.cs, Building.cs, Floor.cs, Room.cs
  PropertyStatus.cs, RoomStatus.cs
  BusinessCode.cs, Money.cs

src/Application/Properties/
  Commands/CreateProperty/
  Commands/UpdateProperty/
  Commands/SetPropertyStatus/
  Commands/CreateBuilding/ ...
  Commands/CreateFloor/ ...
  Commands/CreateRoom/ ...
  Commands/UpdateRoom/
  Commands/SetRoomStatus/
  Queries/GetProperties/
  Queries/GetProperty/
  Queries/GetRooms/
  Queries/GetRoom/

src/Infrastructure/Data/Configurations/Properties/
  PropertyConfiguration.cs
  BuildingConfiguration.cs
  FloorConfiguration.cs
  RoomConfiguration.cs

src/Infrastructure/Identity/
  UserPropertyScope.cs
  PropertyScopeResolver.cs

src/Web/Endpoints/
  Properties.cs, Buildings.cs, Floors.cs, Rooms.cs

tests/*/Properties/
  tests grouped by the same use-case names
```

Update existing files only when a slice has a real consumer:

- `IApplicationDbContext` and `ApplicationDbContext` for business sets;
- Infrastructure dependency registration for the resolver/classifier;
- audit actions, resources, reason codes, and event schema;
- `IAccessService`/`AccessService` for scope assignment;
- test fixtures for assigned actors and authenticated HTTP requests.

## 11. Guardrails

Do not add:

- Generic Repository or a speculative UnitOfWork;
- a cached PropertyScope before correctness is measured;
- editable availability/current occupant count;
- public arbitrary status mutation;
- hard-delete endpoints;
- client-provided capability, role, or trusted scope claims;
- full request/entity serialization in logs or audit;
- Tenant, Contract, Occupancy, Meter, report, or future-P2 placeholder entities;
- automatic retries that reuse a stale actor/scope snapshot;
- in-memory-provider tests as proof of PostgreSQL constraints, transactions, or `xmin` behavior.

Stage 2 is complete only when its production paths, migrations, authorization, audit, and concurrent
failure behavior are verified together on PostgreSQL, and downstream-owned acceptance clauses remain
honestly marked as deferred rather than simulated.
