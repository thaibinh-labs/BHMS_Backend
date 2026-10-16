# Modular audit visibility policy

Decision date: 2026-10-13. This implements the selected stricter visibility design: module-owned definitions, alignment with existing access-read permissions, and an additive actor-access redaction flag. It supersedes the broad resource-type rules from the initial audit read slice.

Follow-up (2026-10-14): [shared audit core](audit-core-implementation.md) synchronizes these definitions with typed producers and new-write validation. The matrix below remains the current read policy; its original verification section records the 2026-10-13 checkpoint.

Business authority: [MG-06](../../BHMS_Specifications/01-domain/user-permission-audit-specification.md), especially REQ-AUDIT-006/007, BR-PERM-003/007/010, BR-PRIVACY-006 and BR-AUDIT-006/007. DEC-074 remains the capability/scope authority. Access-read alignment follows current `GetMemberAccessAsync` and `GetRolesAsync`: member values require access.users.manage; Property role reads allow access.roles.manage or access.users.manage. These are current-reader permissions, not permissions from historical actor snapshots.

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

Known events expose historical actor role labels/known capability keys only to Owner or current access.roles.manage/access.users.manage at the event's Property. Unknown events hide these values even for Owner. Role IDs, actor ID/kind, changed field names and event metadata remain available. Unknown capability keys are filtered even when snapshot access is allowed. `isActorAccessRedacted` reports actual withheld values; an empty snapshot alone is not redaction. This is independent of current actor-directory lookup, which continues to require audit access without administration capabilities.

An action/resource mismatch behaves like an unknown definition. Unknown events remain searchable; values, reasons and references stay hidden pending explicit classification. Unexpected minimized values redact both sides of the change. No producer, stored event, permission key, cursor, SQL query, index or migration is changed by this policy update; the three Access action literals now have equivalent named constants.

## Module extension checklist

- [x] Keep the shared evaluator and projector separate from module rules.
- [x] Validate catalog definitions before requests and derive filter metadata from them.
- [x] Apply the explicit producer matrix and access-read requirements.
- [x] Publish isActorAccessRedacted in the detail contract and runtime OpenAPI.
- [x] Add inventory, denial, marker, permission, snapshot and synthetic-module tests.
- [x] Record final build and regression results below after execution.

For a new module, implement `IAuditDefinitionProvider` beside its Application use cases and add it to the explicit provider list in Application dependency registration. Declare stable action/resource pairs, exact field names, current capability requirements, minimized marker sets when applicable, and reason/reference policy. Include producer coverage and reader/scope tests. Retain old definitions or explicitly reviewed historical aliases when producers evolve. Do not infer policies from a field name, required mutation capability, action prefix or current CLR entity attributes. Resource-dependent rules beyond the current context must be designed with the owning module; undeclared values remain denied until then.

## Verification

Verified on 2026-10-13:

| Gate | Result |
| --- | --- |
| Release solution build | Passed; zero warnings/errors |
| Application unit tests | 129 passed |
| Web functional tests | 27 passed |
| Application functional tests with PostgreSQL | 112 passed |
| Diff whitespace and document links | Passed |

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
git diff --check
```

Unit coverage inventories all 23 current actions and their producer field sets; tests action/resource mismatches, unexpected markers, current capability requirements, snapshot flags, duplicate definitions/fields, unknown capability requirements and a synthetic module. Real PostgreSQL tests cover audit-only/users/roles/Owner readers, cross-Property value isolation, revocation, unknown historical events, malformed stored values, actor lookup independence and HTTP/OpenAPI publication of the boolean flag. One rewritten lifecycle fixture initially omitted its required resource reference; it was corrected and the complete PostgreSQL suite then passed.

The SQL adapter and existing index/migration files have no changes relative to the pre-refactor staged baseline. No extra database lookups were added: the immutable catalog is built once, summary projection uses a keyed lookup and detail uses the already resolved Property context. The previous 1M/10M measurements remain historical adapter evidence and were not rerun; this change does not claim a new end-to-end benchmark or production deployment. Existing staged work was preserved and this refactor was left unstaged.
