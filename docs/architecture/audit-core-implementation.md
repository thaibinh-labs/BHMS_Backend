# Shared audit core implementation

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Application / shared audit and module producers |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-20 (shared mutation audit ownership/source review; checks in C4 evidence) |

Implementation date: 2026-10-14. This follows the selected plan to centralize audit contracts and validation while retaining module-owned business orchestration. Business authority remains [MG-06](../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md), DEC-074, and the existing approved backend checkpoints. Read authorization and masking follow [the visibility policy](audit-visibility-policy.md); public endpoints follow [the read contract](../integration/audit/audit-read-api-contract.md).

## Architecture and ownership

```mermaid
flowchart TD
    D[Module audit definitions and typed fields] --> C[Immutable AuditContractCatalog]
    D --> F[Module payload factories]
    F --> E[AuditEventFactory]
    E --> S[IAuditService: ApplicationAuditService]
    C --> S
    S --> V[ValidatedAuditEvent: frozen private copy]
    V --> W[IAuditEventWriter: AuditEventWriter]
    W --> B[Succeeded: existing business DbContext and transaction]
    W --> N[Denied: independent AuditDbContext after executor cleanup]
    C --> P[AuditReadProjector]
    R[Scoped audit query and current reader context] --> P
```

| Component | Responsibility |
| --- | --- |
| `Application/Common/Auditing/AuditOperationDefinition.cs` | Canonical action/resource/capability metadata, supported fields, write requirements, and independent read visibility |
| Resource-owned `*AuditDefinitions.cs` under Application modules and hierarchy resources | Operation inventory and typed field definitions; all 23 existing actions |
| Resource-owned `*AuditEvents.cs` beside their definitions | Compare business state where applicable and encode minimal field values once |
| `AuditEventFactory` and `IAuditedRequest.AuditOperation` | Derive event metadata from the same canonical operation for success and denial |
| `AuditContractCatalog` | Validate definitions at Application registration; provide immutable lookups to writes, projection, and filter options |
| `ApplicationAuditService` and `ValidatedAuditEvent` | Validate new writes, copy mutable input collections, and expose only validated envelopes to the writer |
| `Infrastructure/Auditing/AuditEventWriter.cs` | Generate UUID v7/UTC/trace metadata, preserve JSON serialization, and persist using the appropriate existing context |
| `Application/Audit/Visibility/AuditReadProjector.cs` | Apply current reader policy to historical values without performing I/O |

`IAuditService` remains the producer-facing port. Infrastructure implements the narrower `IAuditEventWriter`, which accepts only an envelope with a private constructor. Application owns write policy; Infrastructure owns persistence. Definitions and visibility requirements now live under `Application/Common/Auditing`, because both the write path and audit reads consume them.

Property auditing lives under `Application/Properties/Auditing`. Building and Floor auditing live under `Application/Properties/Hierarchy/Buildings/Auditing` and `Application/Properties/Hierarchy/Floors/Auditing`, respectively. Each resource owns its definitions, factory, and applicable snapshot types; `FloorDetailsAuditSnapshot` is colocated with Floor auditing. All three definition providers are registered explicitly in the shared catalog alongside Users and Access.

Each hierarchy provider declares its four operations directly: create, update, deactivate, and reactivate. There is no resource-type switch, shared operation builder, or dependency from Building/Floor auditing to Property audit definitions/factories. The small Code/Name/Status and visibility declarations are deliberately owned per resource so future changes cannot silently alter siblings. Property retains Address/Description; Floor owns DisplayOrder. Property creation/lifecycle requires `property.create`; Property updates and all Building/Floor mutations require `property.manage`. Lifecycle reason visibility continues to require `property.manage` or Owner audit access independently of the mutation capability.

`MutationExecutor` owns Serializable transactions, rollback/dispose/tracking cleanup, bounded
technical retries, and independent denial completion for Properties, Users, and Access. Modules
retain authorization, ordered locks, explicit revision guards, domain changes, access invalidation,
and success-audit staging. The Users runner and Access coordinator capture authoritative actor and
resource metadata inside each attempt; denial preparation after cleanup performs no enrichment read.
Self-service password policy remains in its handler. Shared execution does not infer a denial from
an arbitrary exception or enroll a request in another authorization behavior.

## Write contracts

Every new draft must resolve an exact registered action/resource pair and match its required capability. Metadata validation checks actor kind/identity shape, nonempty identifiers, Property/global context, reason/reference requirements, and the existing metadata size limits.

Successful events require a resource ID and no denial code. Denials require a nonblank bounded reason code and contain no changed values, business reason, or resource reference. Missing authoritative Property context is allowed on denials where the existing authorization path has not resolved the resource; successful Property operations require it.

| Successful operation | Field contract |
| --- | --- |
| Property/Building/Floor create | Fixed `Code`, `Status` |
| Property update | Any subset of `Name`, `Address`, `Description`, including empty |
| Building update | Optional `Name`, including empty |
| Floor update | Any subset of `Name`, `DisplayOrder`, including empty |
| Hierarchy deactivate/reactivate | Fixed `Status`; required business reason and safe code reference |
| Bootstrap Owner | Fixed `IsActive`, `Role` |
| Account create | Fixed `IsActive`, `IsGlobalOwner`, `Profile`, `Assignments`; required reason |
| Account profile/status | Fixed `DisplayName` / `IsActive`; required reason |
| Administrator password reset | Empty changes; required reason |
| Self-service password change | Empty changes |
| Global access replacement | Fixed `IsGlobalOwner`, `Assignments` |
| Property member access replacement | Fixed `RoleId`, `Grants` |
| Role creation | Fixed `Capabilities` |
| Role capability update | Fixed `Capabilities`, `IsActive` |
| Development access reset | Fixed `DeactivatedStaffIds` |

Duplicate or undeclared fields and values outside their registered encoding are rejected before the writer is called. Conditional updates use an allowlist without requiring every possible field. Fixed-field operations require their complete declared set. Nullable `RoleId` and `DisplayOrder` can be cleared; other current fields require a nonnull after value. Null before values preserve creation/absence semantics.

Typed fields own encoding and validation. Address/description become `set`/`unset`; profile creation/update use `Created`/`Changed`; booleans remain `True`/`False`; GUIDs use `D`; integers use invariant culture; capability/identifier/assignment lists retain their sorted persisted formats. The gateway validates already encoded values and never encodes them again. Read visibility and write presence requirements are separate: hiding a reason from a reader does not authorize storing a reason on an unrelated operation.

An invalid draft raises `AuditContractViolationException`, an internal programming failure. The existing Web unexpected-error path returns the generic 500 contract. It is not a client validation error and is not classified as a business denial. Logging includes only the bounded violation category, without submitted values. An audit failure prevents the required business mutation from committing, including Identity writes already saved within the surrounding transaction.

## Historical compatibility and query boundaries

No event schema version, migration, new outcome, permission, endpoint, or event action was introduced. Action codes, field names, JSON shapes, workflow references, sorting, and the append-only database contract remain unchanged. Existing onboarding workflow references are retained.

Strict validation applies to new writes. Historical events continue through the existing masked fallback: unknown action/resource pairs and undeclared fields remain searchable while values/reasons/references are hidden; unexpected minimized markers redact both values. Legacy fixtures are inserted through parameterized privileged test SQL, never through a production bypass.

The shared core preserves the independent audit read SQL, cursor, and index boundaries. No per-event database queries or reflection were added. Catalog construction happens once; write validation and collection copying are proportional to the current payload size. The earlier 1M/10M benchmark results remain [historical read-adapter evidence](../evidence/audit/audit-read-api-evidence.md), not a performance rerun of this change.

## Extending a module

1. Define a stable operation beside its Application use cases in the owning resource's auditing directory. Declare the authoritative mutation capability/context separately from current-reader visibility. Add a resource-owned provider rather than extending another resource's builder with type-specific branches.
2. Define typed fields with safe encoding, encoded-value validation, and explicit null/marker semantics. Declare fixed fields or the supported conditional subset; never derive policy from a name or CLR entity.
3. Add a module factory that consumes authorized business state and emits only minimal approved changes. Derive success and denial metadata from the same operation. Resolve Property scope in the use case before staging success.
4. Register the provider in Application composition. Use `IAuditService` inside the existing transaction or after rollback for a recognized denial. Do not invoke `IAuditEventWriter` directly.
5. Test producer branches, unsupported values/fields, current-reader masking/scope, and rollback on audit failure. Retain old definitions or explicitly reviewed aliases when stored contracts evolve.

This implementation does not interpret future module examples as released business contracts. New events, sensitive fields, linked-resource workflows, or an additional `Failed` outcome still require their owning business decision; broad MG-06 failure wording does not silently expand the currently selected Succeeded/Denied checkpoint.

### Typed producer snapshots (2026-10-16)

Multi-field updates use two transient Application snapshots instead of alternating scalar before/after parameters. Access factories accept `UserAccessAuditSnapshot`, `MemberAccessAuditSnapshot`, or `RoleAuditSnapshot`; Property and Floor updates accept `PropertyDetailsAuditSnapshot` or `FloorDetailsAuditSnapshot`. Single-field, creation, reset, and minimized User marker factories retain their compact interfaces.

Capture before state from authorized authoritative reads before mutation, inside the existing transaction/retry callback. Capture after state from the completed domain mutation or the final applied access values already available in that callback. Do not add reads or move transaction, authorization, denial, or invalidation responsibilities into the factory.

```csharp
var before = new PropertyDetailsAuditSnapshot(property.Name, property.Address, property.Description);
property.UpdateDetails(request.Name, request.Address, request.Description);
var after = new PropertyDetailsAuditSnapshot(property.Name, property.Address, property.Description);
var changes = PropertyAuditEvents.Updated(before, after);
```

Access snapshots own read-only copies of their collections, including each assignment's nested extra capabilities. Property/Floor snapshots contain only immutable scalar values. These inputs are never serialized as event payloads, exposed through HTTP, or logged; only the existing explicit field mappings reach the gateway.

Keep mappings explicit, for example `AccessAuditDefinitions.IsActive.Change(before.IsActive, after.IsActive)`. Fixed-field Access operations emit every declared field even when unchanged. Conditional Property/hierarchy updates compare raw values first and encode only changed fields: replacing a nonnull address with another nonnull address still emits `Address: set -> set`. Comparing minimized markers instead would lose that change. Nullable Role/DisplayOrder clearing and empty conditional change sets retain their existing meaning.

New operations should use an operation-specific snapshot when paired inputs become cumbersome. Do not introduce whole-entity snapshots, reflection-based diffing, or generic selector bindings. User profile/password producers continue emitting only the approved markers or empty changes, without personal or credential values.


## Persistence and rejection invariants

Successful business mutations and required success audit share the executor-owned transaction,
including intermediate Identity saves. Failed attempts roll back, dispose, and clear tracking before
classification or an independent denied write. Explicit stale client revisions and recognized
sensitive duplicate keys produce one minimized denial with the module's stable reason. Raw
EF/Identity concurrency returns an immediate neutral conflict without retry or denial. Serialization
and deadlock failures use one total attempt for Properties and three for Users/Access; exhaustion
returns the same neutral conflict without a denial. No mutation conflict includes `currentVersion`.

Malformed input, audit-read rejections, cancellation, and unknown infrastructure failures do not
become business-denial events. Required audit failures propagate; denied-write, cleanup, and
post-commit projection faults are never retried. The pipeline retains ownership of pre-handler
mutation denials, so a stopped handler cannot duplicate them. See
[result handling](result-handling.md) and the
[accepted execution decision](../implementation/decisions/shared-mutation-execution.md).

Audit events are append-only: both EF contexts reject modified/deleted events, and the PostgreSQL
trigger rejects direct UPDATE/DELETE. Historical actor/resource identifiers have no foreign-key
dependency on live users, roles, or resources. The database migration is part of this invariant;
provider mocks cannot prove it. Do not expose stored audit details directly through HTTP.

## Verification evidence

The [shared-core verification record](../evidence/audit/audit-core-evidence.md) retains the
2026-10-14 and 2026-10-16 results, including blocked PostgreSQL follow-ups. The
[foundation history](../archive/history/audit-foundation.md) retains the original write checkpoint.
These are historical observations, not new performance or deployment acceptance.
