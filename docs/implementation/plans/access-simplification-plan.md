# Access simplification and request flow: implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | draft |
| Owner | Binh Vo |
| Authority | Owner decisions of 2026-11-26 (this page, "Decisions"); a new specification decision is the first work item and must be approved before code changes; [coding standard](../../development/coding-standard.md) |
| Last reviewed | 2026-11-26 (source review and size measurement; no tests run) |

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
- **Dependency:** the specification currently requires custom roles, editable mappings, individual
  grants and delegated administration. Work item 1 records the replacement decision in
  `BHMS_Specifications`. No code changes before that decision is approved.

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
| D6 | The assignment stores `Role` as a column on `UserPropertyScopes`; the foreign key to custom roles goes | A data migration converts existing rows |
| D7 | Development data for custom roles and grants is removed by a new migration; shared migrations are not edited | Existing development databases lose that data |
| D8 | The work runs on `refactor/access-simplification`, created after `refactor/backend-cleanup` is opened as a pull request | Each branch gets a reviewable pull request |
| D9 | Simplifying audit reads is a separate plan, written after work item 5 | Audit read behaviour is unchanged by this plan |

## Checkpoints

Each numbered item is one commit and passes tier 2. The full suite runs once at the end of each
group. The order keeps the build green and the tests passing after every commit.

### 1. Specification and branch

- [ ] 1.1 Add a decision to the `BHMS_Specifications` decision log (Vietnamese, business rules only):
  three fixed roles; no custom roles, grants or delegated administration; access read on every
  request; denial audit. List the REQ and AC items it replaces.
- [ ] 1.2 Update `01-domain/user-permission-audit-specification.md` sections 2–4, 9 and 11 to match.
- [ ] 1.3 Create the branch from D8.

### 2. Lock current behaviour

- [ ] 2.1 List the tests that go with removed features (custom roles, grants, delegation) and the
  tests that must keep passing (scope, Owner-only, masking, last Owner, audit), in an appendix to this
  plan.
- [ ] 2.2 Add HTTP tests for the role matrix: each capability for Owner, Manager and Cashier on one
  representative endpoint. They pass on the current code.

### 3. Fixed capability matrix

- [ ] 3.1 `AccessReader` computes capabilities from `CapabilityCatalog.DefaultRoleMappings` by role
  name and stops reading `RolePermissions` and grants.
- [ ] 3.2 Replace `access.users.manage` and `access.roles.manage` with one Owner-only check.

### 4. Remove access features (backend)

- [ ] 4.1 Remove `CreatePropertyRole`, `UpdateRole`/`UpdatePropertyRole`, the Property role list and
  their routes; update OpenAPI and `docs/integration/access/`.
- [ ] 4.2 Remove grants: `ReplaceMemberAccess` and `GetMemberAccess`. `ReplaceUserAccess` takes a
  list of (Property, Role) pairs.
- [ ] 4.3 Remove delegation checks (indirect self-change, exceeding the actor, role revisions). Remove
  unused audit actions and reason codes, keeping their display labels so existing events still read.
- [ ] 4.4 Reduce `IAccessStore` and `AccessStore` to users, assignments, the Owner flag and the
  active-Owner count.
- [ ] 4.5 Reduce `AccessInvariantsInterceptor` to the rules that still apply.

### 5. Data

- [ ] 5.1 Migration: add `Role` to `UserPropertyScopes`, fill it from the Manager and Cashier role
  IDs, and remove assignments that point to custom roles.
- [ ] 5.2 Migration: drop `UserPropertyGrants`, `RolePermissions`, `PermissionDefinitions` and the
  custom role rows.
- [ ] 5.3 Update the bootstrap Owner and development seed.

### 6. Pipeline

- [ ] 6.1 Add scoped `ICurrentAccess`; the authorization behaviour fills it.
- [ ] 6.2 Read handlers use `ICurrentAccess` instead of `GetPropertyAccessAsync` or the scope
  resolver, and drop their `currentUser.Id` checks.
- [ ] 6.3 Add `TransactionBehaviour` for commands: Serializable, one attempt, unique-constraint
  translation, 409 on conflict.
- [ ] 6.4 Write the business-rejection denial audit in the pipeline, after rollback.
- [ ] 6.5 Architecture test: command handlers do not call `GetPropertyAccessAsync`, `MutationAudit`
  or `MutationExecutor`.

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

### 8. Query helper convention

- [ ] 8.1 `TenantQueries.ActiveAt(propertyId)` replaces the 10 copies of the active-link rule.
- [ ] 8.2 `<Aggregate>Queries.FindInPropertyAsync` for Contract, Room, Building and Floor; business
  checks move to `<Module>Rules`.
- [ ] 8.3 Record the convention in `docs/development/coding-standard.md`.

### 9. Audit reads (separate plan)

- [ ] 9.1 Write the plan after group 6: drop the access-version re-check, base visibility on
  `ICurrentAccess`, and review masking and cursor paging.

### 10. Frontend

- [ ] 10.1 `features/access`: remove the role editor, permission matrix and grants; the assignment
  editor chooses a Property and a role.
- [ ] 10.2 Update the adapter and Zod schemas to the new contract.
- [ ] 10.3 Review capability-based UI visibility; Playwright flows for Manager and Cashier.

### 11. Close-out

- [ ] 11.1 Update `docs/architecture/application-overview.md`,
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

## Status and evidence

Not started. Results are recorded here per group as work completes.
