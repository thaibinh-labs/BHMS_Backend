# Modular audit visibility policy

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Audit / current-reader projection |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-28 (neutral Access references retain masking and current-directory gates) |

Audit visibility uses module-owned definitions, current access-read requirements, and an explicit
actor-access redaction flag. This supersedes the broad resource-type rules from the initial read slice.
The [shared audit core](audit-core-implementation.md) synchronizes definitions with typed producers
and new-write validation. Dated 2026-10-13 results are in the
[verification record](../evidence/audit/audit-visibility-evidence.md); they were not rerun for this migration.

Business authority: [MG-06](../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md), especially REQ-AUDIT-006/007, BR-PERM-003/007/010, BR-PRIVACY-006 and BR-AUDIT-006/007. DEC-074 remains the capability/scope authority. Access-read alignment follows current `GetMemberAccessAsync` and `GetRolesAsync`: member values require access.users.manage; Property role reads allow access.roles.manage or access.users.manage. These are current-reader permissions, not permissions from historical actor snapshots.

## Ownership and flow

1. Existing handlers authorize and query within audit.read Property scope. Global/null-Property events remain Owner-only. Resolve current detail capabilities at the event's Property and retain the access-version recheck.
2. `PropertyAuditDefinitions`, `BuildingAuditDefinitions`, `FloorAuditDefinitions`, `UserAuditDefinitions`, and `AccessAuditDefinitions` declare `AuditOperationDefinition` instances beside their owning Application resources. Typed fields provide both safe write encoding and explicit read visibility. Producers use resource-owned factories and the shared Application gateway while keeping their existing transactions.
3. `AuditContractCatalog` copies definitions into immutable keyed lookups during Application service registration. Invalid duplicate events/fields or unknown capability requirements prevent startup. Filter options and new-write validation use the same catalog. Shared definitions/requirements live in `Application/Common/Auditing`; read projection stays in `Application/Audit/Visibility`.
4. `AuditReadProjector` resolves one definition and projects summaries/details using `AuditReaderContext`. It performs no I/O and rejects another Property's permission context. Visibility requirements explicitly allow an audit reader, Owner, or Owner/current capabilities; Denied never grants an Owner bypass.

The common projector has no Property/User/Access action switches. Actor access uses the Access module's role-read requirement supplied during catalog composition. Catalog, requirements, marker sets and reader capabilities are immutable. There is no runtime reflection, database-configured policy or per-event permission lookup.

## Complete current producer matrix

Every field not listed is redacted, including for Owner. Requirements below apply after audit event authorization. Null before/after values preserve absence. Non-null minimized values must match their exact allowed markers.

| Action | Resource | Allowed change values | Requirement | Reason / reference |
| --- | --- | --- | --- | --- |
| property.create / building.create / floor.create | Respective hierarchy type | Code, Status | Audit reader | Both hidden |
| property.update | Property | Name; Address/Description markers `set`/`unset` | Owner or property.read | Both hidden |
| building.update | Building | Name | Owner or property.read | Both hidden |
| floor.update | Floor | Name, DisplayOrder | Owner or property.read | Both hidden |
| property/building/floor deactivate/reactivate | Respective hierarchy type | Status | Audit reader | Reason: Owner or property.manage; reference: safe code |
| identity.bootstrap_owner | User | IsActive, Role | Owner | Both hidden |
| identity.user.create | User | IsActive, IsGlobalOwner, Profile marker `Created`, Assignments | Owner | Reason: Owner; reference hidden |
| identity.user.profile.update | User | DisplayName marker `Changed` | Owner | Reason: Owner; reference hidden |
| identity.user.status.set | User | IsActive | Owner | Reason: Owner; reference hidden |
| identity.user.password.reset | User | None | — | Reason: Owner; reference hidden |
| identity.user.password.change | User | None | — | Both hidden |
| access.user.replace | User | IsGlobalOwner, Assignments | Owner | Both hidden |
| access.development.reset | User | DeactivatedStaffIds | Owner | Both hidden |
| access.property.replace | User | RoleId, Grants | Owner or access.users.manage | Both hidden |
| access.role.create | Role | Capabilities | Owner or access.roles.manage or access.users.manage | Both hidden |
| access.role.capabilities.set | Role | Capabilities, IsActive | Same role-read rule | Both hidden |

Known events expose historical actor role labels/known capability keys only to Owner or current access.roles.manage/access.users.manage at the event's Property. Unknown events hide these values even for Owner. Role IDs, actor ID/kind, changed field names and event metadata remain available. Unknown capability keys are filtered even when snapshot access is allowed. `actorAccessSnapshot.isRedacted` reports actual withheld values; an empty snapshot alone is not redaction. This is independent of current actor-directory lookup, which continues to require audit access without administration capabilities.

An action/resource mismatch behaves like an unknown definition. Unknown events remain searchable;
values, reasons and references stay hidden pending explicit classification. Unexpected minimized
values redact both sides of the change. Read visibility is independent of producer contracts,
stored events, cursor protection, SQL queries, and migration ownership.

## Module extension guidance

- Keep the shared evaluator and projector separate from module rules.
- Validate catalog definitions before requests and derive filter metadata from them.
- Apply the explicit producer matrix and access-read requirements.
- Publish actorAccessSnapshot.isRedacted in the detail contract and runtime OpenAPI.
- Add inventory, denial, marker, permission, snapshot and synthetic-module tests.
- Record new build and regression results in a dated evidence document.

For a new module, implement `IAuditDefinitionProvider` beside its Application use cases and add it to the explicit provider list in Application dependency registration. Declare stable action/resource pairs, exact field names, current capability requirements, minimized marker sets when applicable, and reason/reference policy. Include producer coverage and reader/scope tests. Retain old definitions or explicitly reviewed historical aliases when producers evolve. Do not infer policies from a field name, required mutation capability, action prefix or current CLR entity attributes. Resource-dependent rules beyond the current context must be designed with the owning module; undeclared values remain denied until then.


## Neutral Access reference visibility

`AccessAuditReferenceEnricher` runs only after the shared projector, before the final reader revision
check. Its exact action/resource/field/context allowlist contributes no references or name lookups
from hidden or malformed fields. Reference identity discovery retains the existing directory gates
and contextual Role ownership/protection checks. Visible recorded IDs may have null current labels;
this neither reveals an undisclosed name nor implies deletion. Historical values, producer contracts
and the pure shared projector remain unchanged. The frontend owns display language. See the
[reference contract](../integration/audit/audit-read-api-contract.md#neutral-detail-references-and-access-values).

## Verification evidence

See the [dated verification record](../evidence/audit/audit-visibility-evidence.md). Historical passes do not establish current acceptance.


## Current identity enrichment

The [Audit API contract](../integration/audit/audit-read-api-contract.md#nested-event-summary-and-detail)
owns the nested response shape and exact identity read rules. Application enriches only safe,
returned summaries after event authorization/masking, before the final reader revision check.
Current User/Role labels use directory authorization separately from actor evidence. Batched
SQL checks target membership/ownership and contextual keys prevent cross-Property reuse.
Known successful targets can resolve; denied/unknown/unsupported targets cannot. Current Property
labels are gated independently. Enrichment does not change stored snapshots, masking, or producer
contracts. The pure projector retains no I/O. Current identity absence never filters out an event.
