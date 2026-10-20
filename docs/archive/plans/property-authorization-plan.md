# Property authorization — DEC-074 implementation and verification plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Completed for the recorded scope. Use current guidance from the [documentation index](../../README.md); deferred checks remain deferred. Historical execution records below were not rerun.

This document is the current backend authorization plan. [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration) and [MG-06](../../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md) define the business target. DEC-073 remains historical. Earlier global staff multi-role unions, fixed StaffRole proposals, locked mappings, and Owner-only property administration are superseded.

Reporting, frontend/navigation, hierarchy descendants, Tenant/Contract/financial business features and production data conversion are outside this change. Existing deferred Stage 2 hierarchy checks remain open. Permission resolution for audit/sensitive-read keys is implemented here; that does not establish future audit/Tenant HTTP workflows.

## Model and runtime

Each active membership has one RoleId. Shared operational defaults are Manager and Cashier/Accountant with editable mappings. A custom operational role has one immutable PropertyId owner. Protected Owner uses the existing global Identity assignment and the canonical ProtectedOwnerResolver: active account, active assignment, active/default/protected Owner role with no property owner. Capabilities never create Owner status.

For Property P, effective staff capabilities are active known/property-eligible RolePermissions union active individual grants at P. Active account, membership, valid role ownership and application-defined permission status are checked. Global staff UserRoles never authorize Property operations, and no fallback combines capabilities from other Properties. Every stored membership has a role; removing a membership deactivates its row.

Property request metadata requires explicit context; global actions resolve protected Owner. Collection queries apply capability-aware scope before filters/count/pagination. UpdateProperty repeats authorization inside its Serializable transaction. Property concurrency, lifecycle and non-disclosing reads remain enforced.

## Delivery checkpoints

| Checkpoint | Resulting behavior | Acceptance / executable evidence |
|---|---|---|
| AUTH-1 — Specification | DEC-074, MG-06, traceability, module map, integration/README revised; DEC-073 history/report workflows preserved | REQ-PERM-001–016; AC-MG06-007–012; documentation validation |
| AUTH-2 — Persistence/context | Role ownership, membership RoleId, grants and opaque user/role AccessVersion; contextual access, canonical Owner resolver | CapabilityAuthorizationTests; PropertyScopePolicyTests; migration/model checks |
| AUTH-3 — Administration | Editable shared/local mappings, existing-member delegation, resulting-permission ceiling, self guards, readable-assignment validation, atomic audit/security stamp/revisions | DelegatesShouldManageExistingMembersAndLocalRolesWithoutEscalation; SharedMappingEditShouldInvalidateAllAssignedUsersAcrossPropertiesButNotUnrelatedUsers; LocalRoleEditShouldInvalidateOnlyAssignedUsersAndRejectRemovingTheirLastReadableAccess; AuditOrInvalidationFailureShouldRollbackMembershipGrantsAndSecurityStamp |
| AUTH-4 — Enforcement/API | Property handlers/listing, explicit global and delegated APIs, revisions, clean /me replacement | PropertyManagementAuthorizationTests; PropertyScopeAndLifecycleTests; HttpContractShouldKeepGlobalAndPropertyAdministrationSeparateAndEnforceRevisions; authorization unit tests |
| AUTH-5 — Migration/reset | Forward migration, explicit Development-only maintenance command, preserved accounts/business/audit/Owners, rebuilt memberships before reactivation | AuthorizationMigrationShouldRollbackAndReapplyOnPostgreSql; DevelopmentResetShouldPreserveOwnersRecordsHistoryAndRequireValidStaffReactivation; migration lifecycle tests |

Implementation and verification are separate: checkpoint evidence is accepted only after its tests/checks pass. The execution record below records observed results; the specification does not claim runtime verification.

## Administration boundaries

Owner manages shared defaults, global accounts/Owners, initial membership onboarding and cross-property assignments. Effective access.users.manage at P authorizes existing members’ Role/grants at P. Effective access.roles.manage at P authorizes local custom role creation/editing. Either management capability permits property role discovery, including shared defaults. A delegate cannot replace other memberships, edit shared/Q roles, onboard/re-onboard members, change global account status or appoint/remove Owners.

Property creation/lifecycle, invoice.correct and payment.correct are hard Owner-only keys. Operational mappings/grants must be known and property-eligible. Delegate changes validate the entire resulting role-plus-grants set against actor effective access. Direct self changes and local-role edits changing the acting delegate’s effective access fail. Redundant edits that preserve effective access do not elevate the actor.

Role reductions/deactivation validate affected assignments: an active staff account retains at least one valid readable membership. Deactivation archives memberships/grants for that role. Shared edits invalidate all affected assigned users across Properties; local edits invalidate assigned users at that Property. A per-user revision/security stamp invalidates that user’s sessions across contexts; unrelated users are untouched.

Writes use Serializable transactions, authorization row locks, concurrency tokens and expected revisions. SQLSTATE 40001/40P01 retry up to three times with cleared tracked state and rebuilt actor snapshots. Stale expected revisions return 409 concurrency_conflict. Mappings/memberships/grants, revisions/security stamps and required success audit share one transaction; failures roll back the complete mutation. Denials use minimized audit payloads.

## Public API contracts

All administration endpoints require authentication. Global account discovery and full access writes require Owner; property endpoints authorize management in the named context. IDs used for scope are validated against authoritative role/membership relationships.

| Method/path | Authority / payload |
|---|---|
| GET /api/Users/me | Identity, IsActive, HasGlobalPropertyAccess, GlobalCapabilities, AccessVersion; legacy Roles/Capabilities fields removed |
| GET /api/v1/properties/{propertyId}/access | Current actor: assigned role, RoleCapabilities, ExtraCapabilities, EffectiveCapabilities, AccessVersion and global-access flag |
| GET /api/v1/users | Owner global account discovery; search/page/pageSize, max 100 |
| GET/PUT /api/v1/users/{userId}/access | Owner full target document/write: accessVersion, isGlobalOwner, assignments [{propertyId, roleId, extraCapabilities}] |
| GET /api/v1/properties/{propertyId}/users | Property member discovery only; search/page/pageSize |
| GET/PUT /api/v1/properties/{propertyId}/users/{userId}/access | Property membership only; write accessVersion, roleId, extraCapabilities. Null roleId removes membership; no other assignments in response |
| GET /api/v1/roles | Owner shared default discovery |
| PUT /api/v1/roles/{roleId} | Owner shared default edit: version, isActive, capabilities |
| GET /api/v1/properties/{propertyId}/roles | Authorized property admin discovers shared operational defaults and local roles |
| POST /api/v1/properties/{propertyId}/roles | access.roles.manage: name, capabilities; creates property-owned custom role |
| PUT /api/v1/properties/{propertyId}/roles/{roleId} | access.roles.manage: version, isActive, capabilities; local custom role only |
| GET /api/v1/access/capabilities | Owner known capability catalog and property eligibility |

GUID revisions are opaque equality values, not counters. Successful mutations return the current revision. Shared Role edits can change a target user revision between member reads/writes, so clients must reload on conflict. A successful self-independent role change may invalidate the editing actor’s token if the actor is also assigned that role; authenticate again as needed.

The /me replacement is breaking. Frontend adaptation is outside this backend change; old clients must consume global access separately from contextual Property access. The retired property-scope endpoint and legacy mutation adapter signatures have been removed; callers must use the explicit revision/role/grants APIs.

## Forward migration and explicit Development reset

Migration PropertyRolesAndDelegatedAccess adds ownership/revisions/DisplayName, required membership RoleId and grants, with restrictive role/property and grant/membership/permission foreign keys. Composite membership identity permits one role at a time. No migration guesses roles from legacy unions, deletes history or resets accounts. Existing business/audit records are preserved. Review generated SQL before deployment; this is not a production conversion strategy.

Back up the Development database and record protected Owner IDs before maintenance. Configure the existing connection through local secrets/environment, then explicitly run:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/Web --no-launch-profile -- --reset-development-access=<protected-owner-guid>
```

The command applies normal Development migrations/seeding, validates active protected Owner authority, performs the reset in one transaction, then exits before listening. It is rejected outside Development. Normal startup never resets access.

Reset preserves accounts, business records, audit history and protected Owner assignments, including inactive Owners. It deactivates legacy staff global assignments, memberships/grants and non-Owner accounts. Unsupported global custom roles are archived/inactive, retaining definitions/mappings/history. It rotates affected access revisions/security stamps and appends minimized audit. Default seeding initializes missing mappings and preserves editable mappings; protected Owner invariants remain enforced.

Rebuild each staff user with Owner full-access writes using explicit default/local RoleIds and grants, while the account remains inactive. Reactivate only after valid readable memberships exist. Never restore global staff unions. Do not execute this Development reset against production; production conversion requires a separately reviewed strategy.

## Verification execution record

Execution results are recorded after the final checks. PostgreSQL suites use isolated Aspire containers, not the user’s Development database. No Development reset was applied to the user’s database.


Observed on 2026-09-29:

| Check | Result |
|---|---|
| Solution build | Pass, 0 warnings/errors |
| Domain / Application / Infrastructure unit suites | 16 / 29 / 12 passed |
| Web functional suite | 24 passed |
| Application functional suite, real PostgreSQL | 55 passed; property isolation, HTTP/OpenAPI, shared/local mapping edits, delegation/revocation races, atomic audit/invalidation rollback and reset/reactivation |
| Infrastructure integration suite, real PostgreSQL | 3 passed; empty/latest idempotent migration, restrictive relationships and latest rollback/reapply |
| EF model drift / generated idempotent SQL | No pending changes; SQL generated/reviewed under ignored artifacts/migrations |
| Documentation / final diff | UTF-8, local links/anchors, requirement references, tables/fences and whitespace validated; reporting/Overview/frontend files unchanged |

All five authorization checkpoints are implemented with the evidence above. This record does not mark deferred hierarchy/financial/reporting/frontend work complete, and does not represent production conversion or an applied reset on the user’s database.
