# Property authorization and access API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-29 (access contract cleanup: fixed role list, one user list, no access read or capability catalog) |

Business authority is [DEC-087](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-087--ba-vai-trò-cố-định-chỉ-owner-quản-trị-quyền) and MG-06. Current route declarations are in [AccessAdministration](../../../src/Web/Endpoints/AccessAdministration.cs).

## Model and runtime

There are three fixed roles. Owner is global: an active account with the active protected Owner
role assignment, resolved by `ProtectedOwnerResolver`; it holds every known capability and needs no
membership. Staff have one active membership per Property, each with the Manager or
Cashier/Accountant role. Role capabilities are fixed in `CapabilityCatalog.DefaultRoleMappings` and
cannot be edited; there are no custom roles and no individual grants.

For Property P, a staff member's capabilities are those of the role on their active membership at
P. Global staff role rows never authorize Property operations, and no capability carries over from
another Property. Removing a membership deactivates its row.

Property request metadata requires explicit context; global actions resolve protected Owner.
Collection queries apply capability-aware scope before filters/count/pagination. Property
concurrency, lifecycle and non-disclosing reads remain enforced.

## Administration boundaries

Only an Owner administers access: accounts, Owner status, memberships and their roles.
`access.users.manage` is an Owner-only capability, like Property creation/lifecycle,
`invoice.correct` and `payment.correct`. `access.roles.manage` was retired on 2026-11-29 with the
fixed roles; the capability catalog endpoint now requires `access.users.manage`. Nobody changes their own access. An
active staff account keeps at least one membership, and at least one active Owner remains. A
per-user revision and security stamp invalidate that user's sessions when their access changes.

Writes use shared Serializable execution, authorization row locks, concurrency tokens, and expected
revisions. SQLSTATE 40001/40P01 permits three total attempts with cleared tracking and rebuilt actor
snapshots. Raw EF/Identity concurrency never retries. Technical exhaustion returns neutral
409 concurrency_conflict without a denial; explicit stale revisions return the same public code
with one minimized business denial. Neither path returns currentVersion. Unknown faults propagate.

The private Access coordinator keeps visibility-before-write-authorization checks and captures denial
metadata inside the transaction. Memberships, revisions/security stamps, and required success audit
share one atomic outcome; entities and reads are rebuilt per attempt. See [C3 evidence](../../evidence/platform/shared-mutation-c3-evidence.md).

## Public API contracts

All administration endpoints require authentication. Global account discovery and full access writes require Owner; property endpoints authorize management in the named context. IDs used for scope are validated against authoritative role/membership relationships.

| Method/path | Authority / payload |
|---|---|
| GET /api/v1/users/me | Identity, IsActive, HasGlobalPropertyAccess, GlobalCapabilities, AccessVersion; legacy Roles/Capabilities fields removed |
| GET /api/v1/properties/{propertyId}/access | Current actor: role name (`Owner`, `Manager` or `CashierAccountant`), EffectiveCapabilities, AccessVersion and global-access flag |
| GET /api/v1/users | Owner account discovery; optional propertyId (active members of that Property, applied before counting and paging), search/page/pageSize, max 100 |
| PUT /api/v1/users/{userId}/access | Owner full access write: accessVersion, isGlobalOwner, assignments [{propertyId, role}], where role is `Manager` or `CashierAccountant`. Returns the account document of GET /api/v1/users/{userId}, which is also where access is read |
| GET /api/v1/roles | Owner: `[{ name, capabilities }]` for the assignable roles `Manager` and `CashierAccountant`, from the capability catalogue; Owner is the `isGlobalOwner` flag, not a listed role |

GUID revisions are opaque equality values, not counters. Successful mutations return the current revision; an access write that changes nothing keeps the revision and the user's sessions. Clients reload on conflict.

Clients consume global access separately from contextual Property access. The prior global union response is retired. The retired property-scope endpoint and legacy mutation adapter signatures have been removed; callers must use the explicit revision and role APIs. Role editing, Property role lists, member access routes and grants were removed with DEC-087.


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
is removed. Global accounts, Owner-only Property lifecycle and capability-specific
audit reads retain their existing boundaries.
