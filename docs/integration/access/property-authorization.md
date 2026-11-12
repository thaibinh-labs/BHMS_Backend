# Property authorization and access API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Access / Application and Identity adapters |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-21 (explicit Property context correction; dated verification recorded separately) |

Business authority is [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration) and MG-06. Current route declarations are in [AccessAdministration](../../../src/Web/Endpoints/AccessAdministration.cs).

## Model and runtime

Each active membership has one RoleId. Shared operational defaults are Manager and Cashier/Accountant with editable mappings. A custom operational role has one immutable PropertyId owner. Protected Owner uses the existing global Identity assignment and the canonical ProtectedOwnerResolver: active account, active assignment, active/default/protected Owner role with no property owner. Capabilities never create Owner status.

For Property P, effective staff capabilities are active known/property-eligible RolePermissions union active individual grants at P. Active account, membership, valid role ownership and application-defined permission status are checked. Global staff UserRoles never authorize Property operations, and no fallback combines capabilities from other Properties. Every stored membership has a role; removing a membership deactivates its row.

Property request metadata requires explicit context; global actions resolve protected Owner. Collection queries apply capability-aware scope before filters/count/pagination. UpdateProperty repeats authorization inside its Serializable transaction. Property concurrency, lifecycle and non-disclosing reads remain enforced.


## Administration boundaries

Owner manages shared defaults, global accounts/Owners, initial membership onboarding and cross-property assignments. Effective access.users.manage at P authorizes existing members’ Role/grants at P. Effective access.roles.manage at P authorizes local custom role creation/editing. Either management capability permits property role discovery, including shared defaults. A delegate cannot replace other memberships, edit shared/Q roles, onboard/re-onboard members, change global account status or appoint/remove Owners.

Property creation/lifecycle, invoice.correct and payment.correct are hard Owner-only keys. Operational mappings/grants must be known and property-eligible. Delegate changes validate the entire resulting role-plus-grants set against actor effective access. Direct self changes and local-role edits changing the acting delegate’s effective access fail. Redundant edits that preserve effective access do not elevate the actor.

Role reductions/deactivation validate affected assignments: an active staff account retains at least one valid readable membership. Deactivation archives memberships/grants for that role and records one member-access audit event per removed membership. Shared edits invalidate all affected assigned users across Properties; local edits invalidate assigned users at that Property. A per-user revision/security stamp invalidates that user’s sessions across contexts; unrelated users are untouched.

Writes use shared Serializable execution, authorization row locks, concurrency tokens, and expected
revisions. SQLSTATE 40001/40P01 permits three total attempts with cleared tracking and rebuilt actor
snapshots. Raw EF/Identity concurrency never retries. Technical exhaustion returns neutral
409 concurrency_conflict without a denial; explicit stale revisions return the same public code
with one minimized business denial. Neither path returns currentVersion. Unknown faults propagate.

The private Access coordinator keeps visibility-before-write-authorization checks and captures denial
metadata inside the transaction. Mappings/memberships/grants, revisions/security stamps, and required
success audit share one atomic outcome. Role creation IDs are stable across retries; entities and
reads are rebuilt per attempt. See [C3 evidence](../../evidence/platform/shared-mutation-c3-evidence.md).

## Public API contracts

All administration endpoints require authentication. Global account discovery and full access writes require Owner; property endpoints authorize management in the named context. IDs used for scope are validated against authoritative role/membership relationships.

| Method/path | Authority / payload |
|---|---|
| GET /api/v1/users/me | Identity, IsActive, HasGlobalPropertyAccess, GlobalCapabilities, AccessVersion; legacy Roles/Capabilities fields removed |
| GET /api/v1/properties/{propertyId}/access | Current actor: assigned role, RoleCapabilities, ExtraCapabilities, EffectiveCapabilities, AccessVersion and global-access flag |
| GET /api/v1/users | Owner global account discovery; search/page/pageSize, max 100 |
| GET/PUT /api/v1/users/{userId}/access | Owner full target document/write: accessVersion, isGlobalOwner, assignments [{propertyId, roleId, extraCapabilities}] |
| GET /api/v1/properties/{propertyId}/users | Property member discovery only; search/page/pageSize |
| GET/PUT /api/v1/properties/{propertyId}/users/{userId}/access | Property membership only; write accessVersion, roleId, extraCapabilities. Null roleId removes membership; no other assignments in response. Responses add the member's `displayName` (falls back to user name, email, then id); an unknown `userId` returns 404 `resource_not_found` |
| GET /api/v1/roles | Owner shared default discovery |
| PUT /api/v1/roles/{roleId} | Owner shared default edit: version, isActive, capabilities |
| GET /api/v1/properties/{propertyId}/roles | Authorized property admin discovers shared operational defaults and local roles |
| POST /api/v1/properties/{propertyId}/roles | access.roles.manage: name, capabilities; creates property-owned custom role |
| PUT /api/v1/properties/{propertyId}/roles/{roleId} | access.roles.manage: version, isActive, capabilities; local custom role only |
| GET /api/v1/access/capabilities | Owner known capability catalog and property eligibility |

GUID revisions are opaque equality values, not counters. Successful mutations return the current revision; a user or member access write that changes nothing keeps the revision and the user's sessions. Shared Role edits can change a target user revision between member reads/writes, so clients must reload on conflict. A successful self-independent role change may invalidate the editing actor’s token if the actor is also assigned that role; authenticate again as needed.

Clients consume global access separately from contextual Property access. The prior global union response is retired. The retired property-scope endpoint and legacy mutation adapter signatures have been removed; callers must use the explicit revision/role/grants APIs.


## Operations and verification

See [authorization maintenance](../../operations/property-authorization-maintenance.md), the [completed implementation plan](../../archive/plans/property-authorization-plan.md), and its dated 2026-09-29 execution record. Current result/error mapping follows [result handling](../../architecture/result-handling.md); no recorded test was rerun for this documentation migration.

## Room Property context

Room create/list/detail/update/lifecycle routes explicitly name the Property under
`/api/v1/properties/{propertyId}/rooms`. Requests use existing Property authorization metadata;
there is no separate Room authorization scope. The shared pipeline checks contextual read/manage
capability before Application field validation. Handlers constrain Room identity and every selected
branch to the requested Property; authorized access to another Property does not permit a mismatch.
Missing/hidden Properties return 404, visible Properties lacking capability return 403, and a missing
or mismatched Room returns 404 after authorization and valid input.

Mutations refresh authoritative access inside their Serializable transaction. User/role locks
serialize access changes against in-flight writes. Reads do not write denial audits. Every Room
operation, including collection reads by Owner, explicitly names its Property; flat Room discovery
is removed. Global accounts/shared roles, Owner-only Property lifecycle and capability-specific
audit reads retain their existing boundaries.
