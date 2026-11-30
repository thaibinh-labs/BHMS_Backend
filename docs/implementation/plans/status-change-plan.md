# Status Change Plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | [DEC-087](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-087--ba-vai-trò-cố-định-chỉ-owner-quản-trị-quyền); [access simplification plan](access-simplification-plan.md) |
| Last reviewed | 2026-11-29 (approved by the owner and delivered the same day) |
| Parent plan | [Access simplification](access-simplification-plan.md); follows the [audit redesign](audit-simplification-plan.md) |
| Scope | Status commands and routes of Property, Building, Floor, Room, Tenant and User accounts; their audit actions, contracts and tests; `AuditedAttribute`/`AuditedCommand` |
| Created | 2026-11-29 |

## 1. Problem

Six resources can be switched between active and inactive, and they are modelled three ways:

| Resource | Command | Audit action | Recorded field |
| --- | --- | --- | --- |
| Property, Building, Floor, Room | `Set<X>StatusCommand` with a `Reactivate` flag | `<x>.deactivate` and `<x>.reactivate`, chosen by the flag | `Status` |
| Tenant | `DeactivateTenantCommand` and `ReactivateTenantCommand` | `tenant.deactivate` and `tenant.reactivate` | none |
| User account | `SetUserAccountStatusCommand` with `IsActive` | `identity.user.status.set` | `IsActive` |

The first form is why `AuditedAttribute.Reactivation` exists: `AuditedCommand` keeps a second
definition and the flag's `PropertyInfo`, checks at startup that both actions exist, share a
resource type and come with a `Reactivate` flag, and picks the action per request by reflection.
Four commands need that special case; no other command does.

## 2. Analysis

What each direction does today:

| Resource | Deactivate guard | Reactivate guard | Effect, both directions | Repeated request |
| --- | --- | --- | --- | --- |
| Property | No active descendant (BR-PROP-006) | — | Status, version, reason | 409 `lifecycle_conflict` |
| Building | No active descendant | Property active (BR-PROP-005) | Status, version, reason | 409 |
| Floor | No active Room | Property and Building active | Status, version, reason | 409 |
| Room | Room is `available`, so no Contract or Occupant (BR-ROOM-011) | Active branch (BR-PROP-005) | Status (`available` ↔ `inactive`), version, reason | 409 |
| Tenant | No active Contract role | — | Status, `LastModified`, version, reason | Success, no audit |
| User | Not the last active Owner (BR-USER-004) | Owner, or a readable staff membership (BR-PERM-016) | `IsActive`, revision, reason, sessions invalidated | Success, no audit |

Findings:

- The two directions differ only in the guard checked before the change. Neither carries its own
  input, changes another aggregate or has its own side effect; User invalidates sessions in both.
  This is the shape of an update with validation branches, not of two business operations.
- The spec names deactivate and reactivate as audited events (MG-06 audit table; MG-01
  `REQ-PROP-004`, `REQ-ROOM-006`; `BR-ROOM-012`), not as separate action codes. A status change
  whose recorded `Status` goes from `active` to `inactive` is a deactivation.
- The HTTP API exposes one `POST` route per direction for every resource, `/deactivate` and
  `/reactivate`, with the same body. The two routes of a resource differ only in the target state.
  Elsewhere the API already sets a part of a resource with `PUT` on a sub-resource
  (`/users/{userId}/access`, `/contracts/{contractId}/participants`).
- A repeated request with the current version and the state already reached returns 409
  `lifecycle_conflict` for the hierarchy and Room, and succeeds without a second event for Tenant
  and User. Only the Tenant rule is in the spec (MG-06: a repeated lifecycle request does not
  duplicate its effect or its success audit).
- Status changes caused by other operations, such as Contract closure moving a Room to `inactive`
  (`Room.ReleaseAndStopRenting`), belong to those operations and are out of scope.

## 3. Design

### 3.1 Rule

A status change is one command per resource with the target state as input. Separate commands are
used only when the directions differ in business effect: their own input, other aggregates
changed, or their own side effects. Guards that differ by direction stay as branches of one handler,
and the domain keeps its `Deactivate`/`Reactivate` transitions.

### 3.2 Commands

| Resource | Command |
| --- | --- |
| Property | `SetPropertyStatusCommand(PropertyId, IsActive, Reason, Version)` |
| Building | `SetBuildingStatusCommand(PropertyId, BuildingId, IsActive, Reason, Version)` |
| Floor | `SetFloorStatusCommand(PropertyId, BuildingId, FloorId, IsActive, Reason, Version)` |
| Room | `SetRoomStatusCommand(PropertyId, RoomId, IsActive, Reason, Version)` |
| Tenant | `SetTenantStatusCommand(PropertyId, TenantId, IsActive, Reason, Version)`, replacing the two Tenant commands |
| User | `SetUserAccountStatusCommand`, unchanged |

`IsActive` replaces `Reactivate`, following the User command. For a Room, `IsActive = true` means
`inactive → available`.

### 3.3 Audit

- One action per resource: `property.status.set`, `building.status.set`, `floor.status.set`,
  `room.status.set`, `tenant.status.set`, next to `identity.user.status.set`. The eight
  `<x>.deactivate`/`<x>.reactivate` actions and both Tenant actions are removed with their labels.
- The direction is the recorded field. Hierarchy and Room keep `Status`. Tenant gains a canonical
  `Status` field in its entity map, visible with `tenant.read`. User keeps `IsActive`.
- Reason and reference rules stay as they are: reason required; hierarchy and Room record a
  reference.
- `AuditedAttribute.Reactivation` and everything that serves it in `AuditedCommand` are removed;
  `Definition(request)` becomes a property, as each command maps to exactly one operation.
- The check constraint `CK_AuditEvents_PropertyLifecycleSnapshot` lists the four new hierarchy
  actions instead of the eight old ones, in a new migration.

### 3.4 API

Each resource replaces its two routes with one `PUT` on a `status` sub-resource:

| Resource | Route | Body |
| --- | --- | --- |
| Property | `PUT /api/v1/properties/{propertyId}/status` | `isActive`, `reason`, `version` |
| Building | `PUT /api/v1/properties/{propertyId}/buildings/{buildingId}/status` | `isActive`, `reason`, `version` |
| Floor | `PUT /api/v1/properties/{propertyId}/buildings/{buildingId}/floors/{floorId}/status` | `isActive`, `reason`, `version` |
| Room | `PUT /api/v1/properties/{propertyId}/rooms/{roomId}/status` | `isActive`, `reason`, `version` |
| Tenant | `PUT /api/v1/properties/{propertyId}/tenants/{tenantId}/status` | `isActive`, `reason`, `version` |
| User account | `PUT /api/v1/users/{userId}/status` | `isActive`, `reason`, `accessVersion` |

Route prefixes follow the existing groups; only the last segment changes. Responses and error
codes stay as they are. The `/deactivate` and `/reactivate` routes are removed, not kept as
aliases. Operations whose directions differ in business effect keep their own action routes, such
as Contract `activate` and `close`.

A `PUT` sets a state, so a repeated request is answered the same way everywhere (S5): when the
resource is already in the requested state and the version is current, the request succeeds,
changes nothing and records no event. A guard that blocks the change itself, such as an occupied
Room or an active descendant, still returns 409 `lifecycle_conflict`. For a Room, `isActive = true`
is already reached when the Room is `available`, `pending_move_in` or `occupied`.

## 4. Decisions

| ID | Topic | Proposal | Status |
| --- | --- | --- | --- |
| S1 | When to split a status change | One command; split only for a different business effect (3.1) | Approved 2026-11-29 |
| S2 | Audit action | One `<resource>.status.set` action; direction in the recorded field | Approved 2026-11-29 |
| S3 | Direction of a denied change | A denial carries no field changes, so a denied deactivation and a denied reactivation share one action and differ only by reason code. Accepted as the minimal record of a rejected outcome (MG-06), as User status denials already are | Approved 2026-11-29 |
| S4 | API | One `PUT .../status` route per resource with `isActive`; the direction routes are removed (3.4) | Approved 2026-11-29 |
| S5 | Repeated request | Everywhere as Tenant and User today: the state already reached succeeds without change or event; hierarchy and Room no longer return 409 for it | Approved 2026-11-29 |
| S6 | Stored events | None migrated: the development database is recreated (owner decision, 2026-11-29) | Approved 2026-11-29 |

## 5. Implementation

Backend branch `refactor/access-audit-simplification`. One commit per item; each passes tier 2.
The frontend is reworked against the new backend contracts in its own round and is not planned
here.

### Group 1 — Backend

- [x] 1.1 Hierarchy and Room status: `IsActive` commands, the already-reached no-op,
  `<x>.status.set` actions and labels, definitions, the `PUT .../status` routes, the constraint
  migration. Tests: the Properties unit and functional tests, where the tests that expect 409 for
  a state already reached now expect a no-op without an event,
  `HierarchyAuditDefinitionTests`, `PropertyAuditMappingTests`, `FloorPersistenceTests`, the
  parity approved file (action names only).
  Layers: Application, Infrastructure, Web.
- [x] 1.2 Tenant status: `SetTenantStatusCommand` with one validator and handler, `Status` in the
  Tenant entity map, `tenant.status.set`, the `PUT .../status` route. Tests: `ContractTenantAndRoomLinkTests`,
  the parity approved file (action and `Status` field), and one new functional test for the
  guards no test covers today: a repeated request in either direction succeeds without a second
  event, and a Manager cannot change a shared Tenant. Layers: Application, Web.
- [x] 1.3 User account status: the `PUT /users/{userId}/status` route with `isActive`. Tests:
  `Users/UserAccountTests.cs`. Layer: Web.
- [x] 1.4 Remove `Reactivation` from `AuditedAttribute` and `AuditedCommand`; `Definition` becomes
  a property used by `AuditRecorder`. Tests: `AuditedCommandTests`, `AuditWriteTests`.
- [x] 1.5 Docs: `docs/architecture/audit-core-implementation.md`, `audit-visibility-policy.md`,
  `docs/integration/audit/audit-read-api-contract.md`, `docs/integration/properties/hierarchy-contract.md`,
  `room-contract.md`, `docs/integration/tenants/tenant-contract.md`,
  `docs/integration/users/user-account-management.md`,
  `docs/implementation/traceability/stage-4-traceability.md`; this plan's status. Evidence files
  under `docs/evidence` are dated records and stay unchanged.

### Group 2 — Verification

- [x] 2.1 Backend unit projects and the affected classes per item; the full backend suite once in
  the background at the end, as the group changes a migration, the audit catalogue and routes.

### Delivery

- 2026-11-29: delivered. Differences from the plan:
  - A repeated Tenant request in either direction was already tested by
    `ContractTenantAndRoomLinkTests`, which now also checks the recorded `Status`; the new test
    covers only that a Manager cannot change a shared Tenant's status.
  - `PropertyResultTransactionTests` relied on reactivating an active resource to get a returned
    lifecycle rejection; that is now a no-op, so the test deactivates a resource that still has an
    active descendant.
  - The constraint change is the migration `MergeStatusAuditActions`. The parity approved file
    changed only in action names and the new Tenant `Status` change.
  - `docs/architecture/result-handling.md` names `BuildingStatusRequest` in its example.

## 6. Tests to change

| Area | Files |
| --- | --- |
| Audit core | `Application.UnitTests/Audit/AuditedCommandTests.cs`, `AuditWriteTests.cs`, `AuditVisibilityTests.cs`, `HierarchyAuditDefinitionTests.cs`, `PropertyAuditMappingTests.cs` |
| Audit functional | `Audit/AuditParityTests.cs` and its approved file, `Audit/AuditReadTests.cs` |
| Properties unit | `BuildingCommandTests.cs`, `FloorCommandTests.cs`, `PropertyManagementCommandTests.cs` |
| Properties functional | `BuildingHierarchyTests`, `BuildingRollbackTests`, `CreatePropertyTests`, `FloorHierarchyTests`, `HierarchyConcurrencyTests`, `HierarchyOpenApiTests`, `PropertyManagementAuthorizationTests`, `PropertyResultTransactionTests`, `PropertyScopeAndLifecycleTests`, `RoomConcurrencyTests`, `RoomHierarchyTests`, `RoomMutationTests`, `SharedPropertyMutationTests` |
| Routes | `Web.FunctionalTests/Modules/BuildingRouteTests.cs`, `FloorRouteTests.cs`, `RoomContractTests.cs`, `TenantContractTests.cs`; `Application.FunctionalTests/Users/UserAccountTests.cs` |
| Tenant and Contract | `Contracts/ContractTenantAndRoomLinkTests.cs`; a new Tenant status test (1.2) |
| Messages | `Common/Messages/ApplicationMessageConsumerTests.cs`, `ModuleErrorMessageTests.cs` |
| Persistence | `Infrastructure.IntegrationTests/Data/FloorPersistenceTests.cs` |
