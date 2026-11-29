# Access simplification and request flow: implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | active |
| Owner | Binh Vo |
| Authority | Owner decisions of 2026-11-26 (this page, "Decisions"); [DEC-087](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-087--ba-vai-trò-cố-định-chỉ-owner-quản-trị-quyền), accepted 2026-11-26; [coding standard](../../development/coding-standard.md) |
| Last reviewed | 2026-11-26 (groups 1 and 2 delivered; role matrix tests run, see Status and evidence) |

Replaces the configurable access model with three fixed roles, and replaces the per-handler
authorization, transaction and audit code with pipeline behaviours. Command handlers keep only
business logic.

## Outcome and authority

- **In scope:** the Access and Users modules, audit write paths, the MediatR pipeline, every command
  handler that uses `MutationExecutor`, the access tables, and the frontend `features/access` and
  `features/users` screens.
- **Out of scope:** idempotency, rate limiting, Tenant and Contract business rules, and modules not
  built yet (Meter, Invoice, Payment, Report). Modules built later use the new flow from the start.
  Simplifying audit reads is a follow-up plan (work item 9).
- **Dependency:** DEC-087 in `BHMS_Specifications` replaces custom roles, editable mappings,
  individual grants and delegated administration with three fixed roles; MG-06 is aligned with it.

## Problem

Measured on 2026-11-26:

| Area | Size |
| --- | --- |
| `src/Application/Access` | about 2,100 lines: 4 commands, 6 queries, mutation runner, assignments, onboarding |
| `src/Application/Users` | about 1,400 lines |
| `src/Application/Audit` | about 1,150 lines |
| `src/Application/Common/{Security,Behaviours,Persistence,Auditing}` | about 1,800 lines |
| `src/Infrastructure/Identity` | about 1,530 lines, plus 216 in `AccessInvariantsInterceptor` |
| Frontend `features/access` / `features/users` | about 4,800 / 4,100 lines |
| `AuditReasonCode` | 57 reason codes |

The Property-scoped command handlers (Tenants 8, Contracts 13, Hierarchy and Rooms 9, Properties 3)
spend about half of their code on authorization and audit plumbing:

1. **Authorization is checked twice and written four ways.** `AuthorizationBehaviour` checks
   `[Authorize]`, then each handler checks access again inside the transaction. That second check is
   written inline (Tenants, Properties), through `ContractMutationAccess.AuthorizeAsync`, through
   `HierarchyMutationAccess.LoadPropertyAsync`, or through the Access and Users runners.
2. **The required capability is declared twice:** once on the request attribute, and again as an
   argument in the handler. Nothing detects a mismatch.
3. **Every handler repeats the same audit steps:** `MutationAudit.Capture`, assigning the actor,
   setting `PrepareDenialAsync = MutationAudit.PrepareDenialAsync` (35 copies), and building a
   `MutationExecution` closure that rebuilds state for each retry. Missing one step either records the
   wrong actor or throws at runtime.
4. **Read handlers look up access again** after the pipeline has already done it (13 handlers), and
   53 handlers re-check `currentUser.Id`, which the pipeline already guarantees.
5. **Shared query rules are copied.** The rule that a Tenant is reachable only through an active link
   at the Property appears in 10 places, including two in the Contracts module. Each module names its
   helpers differently (`TenantReadAccess`, `RoomReadQuery`, `ContractMutationAccess`,
   `HierarchyMutationAccess`).

Most of this cost comes from the access model, not from how the code is written. Custom
Property-owned roles, editable mappings, individual grants and delegated administration bring role
revisions, self-change guards, "result must not exceed the actor's access" checks, and access-version
invalidation. Restructuring the code while keeping that model would move the complexity, not
remove it.

## Requirements kept

| Requirement | Specification source |
| --- | --- |
| Staff accounts, active/inactive, no hard delete | REQ-USER-001–004, BR-USER-006/007 |
| At least one active Owner | REQ-USER-005, BR-USER-004 |
| Owner has every capability at every Property | 4.1, 4.3 |
| Staff see only assigned Properties, with one role per Property | REQ-PERM-001/003, BR-PERM-011 |
| Owner-only: Property create and lifecycle, Invoice and Payment corrections, account and access management | REQ-PERM-008, BR-PERM-009 |
| Cashier does not see sensitive Tenant data | REQ-PRIVACY-001–006, DEC-075/076 |
| Scope applied before filters, counts and paging | REQ-PERM-005, BR-PERM-003 |
| A child resource takes its Property from stored relationships | BR-PERM-004, REQ-PERM-007 |
| An access change applies from the next request | REQ-PERM-012 |
| Append-only audit, committed with the successful mutation | REQ-AUDIT-001–005, BR-AUDIT-001 |
| Denied and failed sensitive commands are audited | REQ-AUDIT-008, BR-AUDIT-002 |
| Audit search scoped and masked by access | REQ-AUDIT-006/007 |

## Removed

| Feature | Specification source | Code it removes |
| --- | --- | --- |
| Property-owned custom roles (`access.roles.manage`) | REQ-PERM-014 | `CreatePropertyRole`, `UpdateRole`/`UpdatePropertyRole`, role revisions, `RoleOutcomeTranslator`, `ProtectedRoleValidator`, frontend role editor and permission matrix |
| Editable Manager and Cashier mappings | REQ-PERM-001/016 | `RolePermissions` and `PermissionDefinitions` tables, assignment revalidation when a role loses capabilities |
| Individual grants | REQ-PERM-010/013, BR-PERM-012/013 | `UserPropertyGrants` table, role-plus-grant union, grant UI |
| Delegated Property administration (`access.users.manage` at a Property) | REQ-PERM-002/015 | "Does not exceed actor" checks, indirect self-change guards, `GetMemberAccess`, `ReplaceMemberAccess` |
| Access re-check inside the transaction | Not in the specification; REQ-CONTRACT-009 covers Room, participants, terms and Deposit only | The in-transaction blocks in 31 handlers and the four helper styles |
| Serializable retry (three attempts) | Technical choice | Closure-style handlers that rebuild state per attempt |
| Access version invalidation | REQ-PERM-012, met by reading access on every request | `GetAccessVersionAsync`, `InvalidateAsync`, the version re-check in audit reads |

Capability constants and `[Authorize]` on requests stay. They are cheap, readable, and Tenant and
Contract rely on them, including `IConditionalPropertyCapabilities` for sensitive Tenant fields. The
security stamp stays for deactivation and password changes.

## Target access model

```text
EffectiveCapabilities(user, property) =
    user is Owner                          → every known capability
    active assignment at property          → DefaultRoleMappings[assignment.Role]
    otherwise                              → none (the Property is not found)
```

- An assignment has a `Role` of `Manager` or `CashierAccountant`. Owner is a global flag on the user.
- `CapabilityCatalog.DefaultRoleMappings` already holds the two staff sets and becomes the only
  source. They match specification table 4.2 as of 2026-11-26.
- Owner-only capabilities (`property.create`, `invoice.correct`, `payment.correct`) stay out of the
  staff sets. `access.users.manage` and `access.roles.manage` become a single Owner-only check.

## Target request flow

```text
HTTP → Logging → Authorization → Validation → Transaction → Handler
                  │                              │
                  │ reads access once (one query) │ Serializable, one attempt
                  │ into scoped ICurrentAccess    │ success: SaveChanges and commit
                  │ 403 plus denial audit         │ failure: rollback, then denial audit
                  │                               │ when the error has a reason code
```

- **`ICurrentAccess`** (scoped) holds `UserId`, `IsOwner`, the role at the route Property,
  `Capabilities` and `AuditActor`. The authorization behaviour fills it. Read handlers and command
  handlers both use it and never look up access again.
- **`TransactionBehaviour`** runs for commands only. It replaces `MutationExecutor`,
  `MutationExecution`, `MutationAttempt`, `MutationAudit` and `MutationProfile`. It translates named
  unique-constraint violations and returns 409 on a concurrency conflict.
- **Denial audit** for business rejections is written by the behaviour after rollback, from
  `ApplicationError.DenialReasonCode` and the `IAuditedRequest` metadata.
- **A handler** loads the resource within the Property through an `<Aggregate>Queries` helper, calls
  the domain, stages the success audit with `ICurrentAccess.AuditActor`, and returns the result.

Example after the change:

```csharp
public async Task<Result<ContractUpdatedDto>> Handle(CancelContractCommand request, CancellationToken ct)
{
    var contract = await context.Contracts.FindInPropertyAsync(request.PropertyId, request.ContractId, ct);
    if (contract.IsFailure) return contract.Error;
    if (contract.Value.Version != request.Version) return ContractErrors.Stale();
    if (await context.ContractDeposits.HasLiveAsync(contract.Value.Id, ct)) return ContractErrors.CancelBlockedByDeposit();
    if (contract.Value.Cancel(request.Reason, access.UserId, clock.GetUtcNow()) != LifecycleTransitionOutcome.Succeeded)
        return ContractErrors.Lifecycle();
    audit.StageSucceeded(request, access.AuditActor, contract.Value.Id, businessReason: request.Reason.Trim());
    return mapper.Map<ContractUpdatedDto>(contract.Value);
}
```

## Decisions

Accepted by the owner on 2026-11-26.

| # | Decision | Consequence |
| --- | --- | --- |
| D1 | Three fixed roles; no custom roles, no editable mappings | Role editing code, tables and UI are removed |
| D2 | No individual grants. If a Cashier later needs sensitive reads, add a role rather than grants | Grant table, union logic and UI are removed |
| D3 | Access is checked once per request, from current data; no re-check inside the transaction | A revocation that lands during a running write takes effect on the next request |
| D4 | Serializable with one attempt for every command; a conflict returns 409 | Users and Access lose automatic retry; handlers become plain code |
| D5 | Business rejections of audited commands are still audited, centrally in the pipeline | BR-AUDIT-002 holds without per-handler code |
| D6 | The assignment stores the role name (`Manager` or `CashierAccountant`) in a `Role` column on `UserPropertyScopes`; `RoleId` and its foreign key go (owner choice, 2026-11-26) | A data migration converts existing rows. The API takes and returns `role` instead of `roleId`; property access returns `role` instead of `roleId` and `roleName`. The `Assignments` audit value becomes `propertyId:Role:` and actor roles carry only a name; events written before the change still read, with role identifiers resolved while the role row exists |
| D7 | Development data for custom roles and grants is removed by a new migration; shared migrations are not edited | Existing development databases lose that data |
| D8 | The work runs on `refactor/access-simplification`, created after `refactor/backend-cleanup` is opened as a pull request. On 2026-11-29 the backend branch became `refactor/access-audit-simplification`, since it also carries the audit redesign. The frontend branch was renamed to the same name the same day (owner decision), so the two pull requests pair by name | Each branch gets a reviewable pull request |
| D9 | Simplifying audit reads is a separate plan, written after work item 5 | Audit read behaviour is unchanged by this plan |

## Checkpoints

Each numbered item is one commit and passes tier 2. The full suite runs once at the end of each
group. The order keeps the build green and the tests passing after every commit.

### 1. Specification and branch

- [x] 1.1 Add a decision to the `BHMS_Specifications` decision log (Vietnamese, business rules only):
  three fixed roles; no custom roles, grants or delegated administration; access read on every
  request; denial audit. List the REQ and AC items it replaces.
- [x] 1.2 Update `01-domain/user-permission-audit-specification.md` sections 2–4, 9 and 11 to match.
- [x] 1.3 Create the branch from D8.

### 2. Lock current behaviour

- [x] 2.1 List the tests that go with removed features (custom roles, grants, delegation) and the
  tests that must keep passing (scope, Owner-only, masking, last Owner, audit), in an appendix to this
  plan ([Appendix: test inventory](#appendix-test-inventory)).
- [x] 2.2 Add HTTP tests for the role matrix: each capability for Owner, Manager and Cashier on one
  representative endpoint. They pass on the current code
  (`tests/Application.FunctionalTests/Access/RoleMatrixTests.cs`).

### 3. Fixed capability matrix

- [x] 3.1 `AccessReader` computes capabilities from `CapabilityCatalog.DefaultRoleMappings` by role
  name and stops reading `RolePermissions` and grants.
- [x] 3.2 Replace `access.users.manage` and `access.roles.manage` with one Owner-only check:
  both are in `CapabilityCatalog.OwnerOnlyKeys`; `access.roles.manage` goes with role editing in 4.1.

### 4. Remove access features (backend)

- [x] 4.1 Remove `CreatePropertyRole`, `UpdateRole`/`UpdatePropertyRole`, the Property role list and
  their routes; update OpenAPI and `docs/integration/access/`.
- [x] 4.2 Remove grants: `ReplaceMemberAccess` and `GetMemberAccess`. `ReplaceUserAccess` takes a
  list of (Property, Role) pairs.
- [x] 4.3 Remove delegation checks (indirect self-change, exceeding the actor, role revisions). Remove
  unused audit actions and reason codes, keeping their display labels so existing events still read.
- [x] 4.4 Reduce `IAccessStore` and `AccessStore` to users, assignments, the Owner flag and the
  active-Owner count.
- [x] 4.5 Reduce `AccessInvariantsInterceptor` to the rules that still apply. Grant, permission definition and
  role mapping guards are gone; role ownership, membership eligibility and the protected Owner role
  guards stay until the role column and table changes in group 5.

### 5. Data

- [x] 5.1 Migration: add `Role` to `UserPropertyScopes`, fill it from the Manager and Cashier role
  IDs, and remove assignments that point to custom roles.
- [x] 5.2 Migration: drop `UserPropertyGrants`, `RolePermissions`, `PermissionDefinitions` and the
  custom role rows.
- [x] 5.3 Update the bootstrap Owner and development seed. The initialiser is the only seed: it
  creates the three fixed role rows and the bootstrap Owner, and no longer writes capability rows.

### 6. Pipeline

- [x] 6.1 Add scoped `ICurrentAccess`; the authorization behaviour fills it.
- [x] 6.2 Read handlers use `ICurrentAccess` instead of `GetPropertyAccessAsync` or the scope
  resolver, and drop their `currentUser.Id` checks.
- [x] 6.3 Add `TransactionBehaviour` for commands: Serializable, one attempt, unique-constraint
  translation, 409 on conflict.
- [x] 6.4 Write the business-rejection denial audit in the pipeline, after rollback.
- [x] 6.5 Architecture test: command handlers do not call `GetPropertyAccessAsync`, `MutationAudit`
  or `MutationExecutor`. It checks the handlers of `ITransactionalRequest` commands, which may not
  depend on `IAccessReader`, `IPropertyScopeResolver`, `MutationExecutor` or the mutation runners;
  it covers each handler as group 7 moves it.

### 7. Move handlers to the new flow (one commit per module)

| Item | Module | Handlers | Removed afterwards |
| --- | --- | --- | --- |
| 7.1 | Hierarchy and Rooms | 9 | `HierarchyMutationAccess`; `RoomMutationAccess` keeps only the active-branch check |
| 7.2 | Properties | 3 | — |
| 7.3 | Tenants | 8 | Inline authorization blocks |
| 7.4 | Contracts | 13 | `ContractMutationAccess.AuthorizeAsync` |
| 7.5 | Users | 4 | Users mutation runner |
| 7.6 | Access | remaining | `AccessMutationRunner`; `AccessAssignments` reduced |
| 7.7 | — | — | `MutationExecutor`, `MutationExecution`, `MutationAttempt`, `MutationAudit`, `MutationProfile` |

For every handler, compare the audit `resourceId`, the returned error and its `DenialReasonCode`
before and after the move. Audit output must not change unless a removed feature caused it.

- [x] 7.1 and 7.2 Hierarchy, Rooms and Properties, in one commit because their rollback and race
  tests share files. `HierarchyMutationAccess` became `HierarchyQueries` (plain loads);
  `RoomMutationAccess` keeps the room load and the active-branch check.
- [x] 7.3 Tenants. Linking keeps its global-access check in the handler: it reaches a Tenant at
  any Property, which no capability expresses.
- [x] 7.4 Contracts. `ContractMutationAccess` keeps loading and rules only.
- [x] 7.5 Users, including the own password change, which also used the runner. The users runner
  and `UserAccountPolicy.RequireOwner` are removed.
- [x] 7.6 Access. `AccessMutationRunner` is removed; `HasChanges` moved to `AccessAuditEvents`.
  Onboarding no longer re-checks management access.
- [x] 7.7 The `Mutation*` types and their tests are removed.

Notes from the move:

- Versions are PostgreSQL `xmin` values, assigned on save. A handler whose response carries a
  version saves before it projects the response; the behaviour still owns commit, rollback and
  error translation.
- Files: `PendingFileDeletes` (scoped) lets a handler release a file after commit or drop a file it
  wrote after rollback; `TransactionBehaviour` deletes them once the outcome is known. A file
  written for a rejected attachment is now deleted, where it was left behind before.
- Account and access writes ran up to three attempts; they now run one, as D3 and 6.3 set. Two
  overlapping writes return 409 to the loser where a retry used to return the business rejection;
  the race tests accept either.
- Audit differences: a not-found Property status change or update records the requested Property
  id, as the authorization behaviour does; a rejected account creation records no resource id, as
  other creations do. The own password change marks `AuditResourceIsActor`, so its denials keep the
  account id.
- `CreateUserAccount`, `SetUserAccountStatus` and `ReplaceUserAccess` still take `IAccessReader`
  to read facts about the target account (Owner count, memberships, the new account's scope). The
  architecture test lists them by name.
- Functional tests that injected faults by building handlers by hand now send commands through the
  pipeline; `TestDbContext` wraps the request's `IApplicationDbContext` for the calling flow.
  Removed with the executor: `PropertyMutationOutcomeTests`, `MutationExecutorTests` and the
  transaction-level cases of `UserAccountHandlerTests`, which `TransactionBehaviourTests` covers.
- Left for the close-out: `IPropertyScopeResolver` has no Application caller; docs and guides
  still describe `MutationExecutor`.

### 8. Query helper convention

- [x] 8.1 `TenantQueries.ActiveAt(propertyId)` replaces the 10 copies of the active-link rule.
  `NotActiveAt` serves the linkable-Tenant search; `TenantReadAccess` is removed.
- [x] 8.2 `<Aggregate>Queries.FindInPropertyAsync` for Contract, Room, Building and Floor; business
  checks move to `<Module>Rules`. Building and Floor share `HierarchyQueries`; Contract
  participants load through `WithParticipants()`. The route Property is loaded with `SingleAsync`,
  because authorization already rejects a missing one; Room creation reuses the active-branch rule.
- [x] 8.3 Record the convention in `docs/development/coding-standard.md`. Its write and
  transaction guidance now describes `TransactionBehaviour`.

### 9. Audit reads (separate plan)

- [x] 9.1 Write the plan after group 6: drop the access-version re-check, base visibility on
  `ICurrentAccess`, and review masking and cursor paging. Written as the
  [audit redesign plan](audit-simplification-plan.md), which covers audit writing as well
  as reading; its decisions were approved on 2026-11-27, and its delivery is tracked there, not
  in this plan. Audit docs and the `access.roles.manage` capability move from group 11 to that plan.
- [x] 9.2 2026-11-29: the audit redesign is delivered. Audit events are recorded by the pipeline
  from `[Audited]` commands and entity maps; audit reads use the request's `audit.read` scope with
  the role at each Property, without an access re-check; cursors are version 2. Role-era audit
  operations are removed, and `access.roles.manage` is no longer a capability: the
  capability catalog endpoint requires `access.users.manage`, and the current user's global
  capabilities no longer list it. The audit docs are updated.

### 10. Frontend

- [x] 10.1 `features/access`: remove the role editor, permission matrix and grants; the assignment
  editor chooses a Property and a role. The backend no longer returns `access.roles.manage`, so
  every frontend check of it (route catalog, access scope, capabilities and role editor hooks) goes
  or moves to `access.users.manage`. Audit detail no longer returns `Role` references.
- [x] 10.2 Update the adapter and Zod schemas to the new contract. Status changes of Property,
  Building, Floor, Room, Tenant and user accounts use one `PUT .../status` route with `isActive`,
  and audit records one `<resource>.status.set` action each
  ([status change plan](status-change-plan.md)). The access contract is cleaned up first
  ([access contract cleanup plan](access-contract-cleanup-plan.md), owner decision 2026-11-29).
- [x] 10.3 Review capability-based UI visibility; Playwright flows for Manager and Cashier.

Delivered 2026-11-29 in the frontend
[access and audit alignment plan](../../../../BHMS_Frontend/docs/archive/plans/access-audit-alignment-plan.md):
access administration moved into Users and `/app/access` was removed (owner decision, 2026-11-29).
The live browser run is still open there.

### 11. Close-out

- [ ] 11.1 Update `docs/architecture/application-overview.md`,
  `docs/architecture/result-handling.md` (it still describes `MutationExecutor`),
  `docs/integration/access/property-authorization.md`,
  `docs/integration/properties/hierarchy-contract.md` and `docs/integration/contracts/contract-contract.md`
  (no in-transaction re-check), and the request flow in the repository `CLAUDE.md`.
- [ ] 11.2 Full backend and frontend suites, plus an end-to-end run against a real backend.
- [ ] 11.3 Move this plan to `docs/archive/plans` with a Result section.

## Estimate

Based on file sizes, not counted line by line:

- Backend: about 3,000–4,500 fewer lines (Access, Users, `Common/Persistence`, interceptor, handlers
  and tests of removed features).
- Frontend: about 2,000–3,000 fewer lines in `features/access`.
- A Property-scoped command handler shrinks from 90–240 lines to about 30–60.

## Risks

| Risk | Mitigation |
| --- | --- |
| Public contract changes (Access routes removed, assignment payload changed) | Backend and frontend change in the same group; `docs/integration/` updated |
| Audit output changes silently when denial audit moves to the pipeline | Per-handler comparison in group 7; `AuditContractTests` |
| A revocation during a running write is not seen by that write | Accepted in D3; the next request is denied |
| Users and Access return 409 instead of retrying | Low write volume; the client shows a retry message |
| Existing audit events use removed actions or reason codes | Display labels kept |

## Appendix: test inventory

Tests that cover access today, sorted by what the plan does with them. "Keep" tests must pass
unchanged through every group; "Rewrite" tests keep their intent with fixed roles; "Remove" tests
cover only removed features and are deleted in the commit that removes the feature.

### Keep unchanged

| Test | Why it matters |
| --- | --- |
| `Access/RoleMatrixTests` | Role capabilities and enforcement per endpoint |
| `Common/Security/CapabilityCatalogTests` (unit) | `DefaultRoleMappings` equal specification table 4.2 |
| `Common/Security/RequestAuthorizationTests` (unit), `Requests/EndpointAuthorizationTests` (Web) | Every request and endpoint declares authorization |
| `Access/PropertyScopePolicyTests`: resolver, read/write eligibility, unchanged-write session | Scope from active assignments only |
| `Access/CapabilityAuthorizationTests.ConcurrentOwnerDemotionsShouldKeepOneProtectedOwner` | Last Owner |
| `Access/AccessAuditReferenceTests.HttpDetailShouldKeepRecordedValuesAndResolveOnlyNeutralCurrentReferences` | Existing events stay readable |
| `Access/AccessFailurePersistenceTests.RequiredDenialFailureShouldPropagateEvenWhenItLooksRetryable` | Denial audit failure is not hidden |
| `Properties/PropertyManagementAuthorizationTests` except the custom reader case | Scope before paging, Cashier denial, Owner-only lifecycle, audit rollback |
| `Properties/PropertyScopeAndLifecycleTests`, `Properties/CreatePropertyTests` | Scope and Owner-only create |
| `Users/UserAccountTests` except the three listed below | Account lifecycle, credentials, audit rollback |
| `AccessOutcomeTests.LastOwnerGuardShouldReturnAnExplicitLifecycleReason`, `MalformedAssignmentsShouldHaveNoDenialMetadata` (unit) | Last Owner and assignment shape |
| Tenant, Contract and Audit functional suites, `Audit/AuditContractTests` | Business behaviour and audit output that group 7 must not change |

### Rewrite with fixed roles

| Test | New intent |
| --- | --- |
| `Access/AccessOutcomeContractTests` | Keep the cases global-scope, missing-capability, self, protected-target, invalid-assignment, readability, protected-state, stale-user, outside-property and shape-assignments; drop the rest |
| `Access/CapabilityAuthorizationTests.ManagerAndCustomRoleWithAdditiveGrantsShouldRemainIsolated` | Manager at A and Cashier at B stay isolated |
| `Access/CapabilityAuthorizationTests.StaleAccessAndRoleRevisionsShouldFailWithoutOverwritingChanges` | Stale user version only |
| `Access/PropertyDelegationContractTests.AuditOrInvalidationFailureShouldRollbackMembershipGrantsAndSecurityStamp` | Audit failure rolls back an assignment change |
| `Access/PropertyScopePolicyTests.WrongPropertyRoleAndOwnerMembershipShouldBeRejected`, `StorageShouldEnforceOneMembershipAndRestrictiveRolePropertyRelationships` | One assignment per Property; Owner is never assigned |
| `Access/AccessAuditProducerTests.AccessProducersShouldPersistExactApprovedBeforeAndAfterValues` | Before and after values of assignment changes |
| `Access/AccessAuditReferenceTests.RoleReferencesShouldRespectOwnershipProtectionAndMaskingAtTheEventProperty` | Role names of fixed roles |
| `Properties/HierarchyAuthorizationTests.CustomRoleAndGrantsShouldAuthorizeOnlyTheirOwnPropertyForEveryMutation` | Manager at A only |
| `Properties/PropertyManagementAuthorizationTests.OwnerCashierAndCustomReaderShouldReceiveOnlyTheirScopedReadModel` | Owner and Cashier only |
| `Properties/RoomAccessRaceTests.RevocationOrCapabilityReductionShouldWaitForAuthorizedMutationThenRejectFreshWrites` | A request after revocation is denied (D3 drops the wait) |
| `Users/UserAccountTests.StaffOnboardingShouldReuseContextualRolesGrantsAndSearchScoping`, `PropertyDelegateShouldBeDeniedEveryGlobalAccountOperation` | Onboarding without grants; staff denied every account operation |
| `Users/UserAccountTests.ConcurrentAccountAndAccessWritesShouldHaveOneWinner` | One winner; the loser gets 409 instead of a retry (D4) |
| `Common/Behaviours/AuthorizationBehaviourTests` (unit) | Also fills `ICurrentAccess` (group 6) |
| `Modules/AccessContractTests` (Web) | New assignment payload and response without revisions |
| Audit read tests that re-check the reader access version | Moved to the audit read plan (group 9) |

### Remove with the feature

| Test | Removed feature |
| --- | --- |
| `Access/CapabilityAuthorizationTests`: `UnknownAndOwnerOnlyCapabilitiesShouldBeRejectedInMappingsAndGrants`, `DelegatesShouldManageExistingMembersAndLocalRolesWithoutEscalation`, `ProtectedOwnerShouldRejectRenameDeletionAndCriticalCapabilityRemoval`, `SharedMappingEditShouldInvalidateAllAssignedUsersAcrossPropertiesButNotUnrelatedUsers` | Mappings, grants, delegation, role editing |
| `Access/PropertyDelegationContractTests`: the other four tests | Delegation, role revisions, in-transaction re-check |
| `Access/AccessFailurePersistenceTests`: `IntermediateRoleSaveShouldRollbackAndUseSharedTransientRetryPolicy`, `RealRoleNameConstraintRaceShouldReturnOneDuplicateAndOneSuccessWithOneDenial` | Custom roles, retry |
| `Access/AccessAuditProducerTests.DeactivatingARoleShouldAuditEachMembershipItRemoves` | Role deactivation |
| `Users/UserAccountTests.InactivePermissionDefinitionShouldNotCreateAnActiveUnreadableStaffAccount` | Permission definitions table |
| `AccessOutcomeTests`: `ProtectedRoleGuardShouldRejectDisabledOrMissingCriticalCapabilities`, `UnknownAndOwnerOnlyKeysShouldRemainSemanticChecksAfterShapeValidation`, `MalformedCapabilityCollectionsShouldHaveNoDenialMetadata` (unit) | Role mappings |
| `Identity/RoleOutcomeTranslatorTests` (Infrastructure unit) | Custom role persistence |
| `Common/Persistence/MutationExecutorTests` (unit) | Replaced by `TransactionBehaviour` tests (group 6, removed in 7.7) |

## Status and evidence

- 2026-11-26: groups 1 and 2 delivered. DEC-087 and the MG-06 alignment are merged in
  `BHMS_Specifications`. `RoleMatrixTests` passed (6 tests) against the current access model.
- 2026-11-26: item 3.1 delivered. Capabilities come from `CapabilityCatalog.DefaultRoleMappings`;
  custom roles and grants no longer grant anything, so tests that set up access through them now
  use the Manager or Cashier role, and tests of role editing, delegation and role revisions were
  removed with this item instead of in group 4. `RoleReferencesShouldRespectOwnershipProtectionAndMaskingAtTheEventProperty`
  and `CallerWithoutSensitiveReadShouldKeepStoredValuesAndBeRejectedForNewOnes` were removed too:
  no fixed role has `tenant.manage` without `tenant.sensitive.read`, so the second case cannot be
  reached over HTTP; the conditional capability check stays covered by
  `AuthorizationBehaviourTests`. Application.FunctionalTests: 476 passed; Application and
  Infrastructure unit tests and Infrastructure.IntegrationTests passed.
- 2026-11-26: item 3.2 delivered. Access administration capabilities are Owner-only in the
  catalogue. Application unit (484), Application functional (476) and Web functional (245) passed.
- 2026-11-26: group 4 delivered in five commits. Role editing, Property role lists, member access
  routes and grants are removed; only an Owner administers access; the access contract is rewritten
  for fixed roles. Application unit (480), Infrastructure unit (72) and integration (42),
  Application functional (461) and Web functional (245) passed after the last commit. The now unused
  role messages in `AccessMessages` are left for the close-out.
- 2026-11-26: group 5 delivered in two commits. Memberships store the role name in a checked `Role`
  column; grant, role mapping and permission definition tables and custom role rows are dropped by
  new migrations, covered by a migration test with rollback and reapply. The `Assignments` audit
  value and access API now use role names; older audit events keep their role identifiers. Domain
  unit (208), Application unit (480), Infrastructure unit (72) and integration (43), Application
  functional (460) and Web functional (245) passed at the end of the group, after two audit test
  expectations were updated to role names.
- 2026-11-26: group 6 delivered in five commits. `ICurrentAccess` carries the user, the route
  Property access (role, capabilities, global flag), the collection scope and the audit actor;
  Property, Room, Contract, Tenant and Owner-only reads use it. `TransactionBehaviour` runs
  `ITransactionalRequest` commands and writes the denial audit after rollback; no command uses it
  yet, so group 7 moves them one module at a time. The full suite passed: Domain unit (208),
  Application unit (490), Infrastructure unit (72) and integration (43), Application functional
  (460) and Web functional (245), after the pipeline registration test learned the new behaviour.
- 2026-11-26: group 7 delivered in six commits. Every command is an `ITransactionalRequest` run by
  `TransactionBehaviour`; the mutation executor, the users and access runners and the
  in-transaction access checks are removed. The full suite passed: Domain unit (208), Application
  unit (404, after the executor and transaction-level handler tests were removed), Infrastructure
  unit (72) and integration (43), Application functional (459) and Web functional (245).
- 2026-11-26: group 8 delivered in three commits. Domain unit (208), Application unit (404) and the
  Properties, Tenants and Contracts classes of Application functional (331) passed. The
  documentation check script needs PowerShell 7, which this machine lacks; it fails the same way
  without these changes.
- 2026-11-27: group 9 delivered as the audit redesign plan, approved by the owner. No code changed.
