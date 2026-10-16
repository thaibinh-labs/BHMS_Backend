# Shared audit core implementation

Implementation date: 2026-10-14. This follows the selected plan to centralize audit contracts and validation while retaining module-owned business orchestration. Business authority remains [MG-06](../../BHMS_Specifications/01-domain/user-permission-audit-specification.md), DEC-074, and the existing approved backend checkpoints. Read authorization and masking follow [the visibility policy](audit-visibility-policy.md); public endpoints follow [the read contract](audit-read-api-contract.md).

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
    W --> N[Denied: independent AuditDbContext after module rollback]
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

Transactions, lock ordering, serializable retries, concurrency handling, access invalidation, and rejection classification stay with their existing module handlers/services. There is no generic transaction or exception-to-denial pipeline. Self-service password changes retain their existing handler-owned denial behavior; adding audit metadata does not enroll them in another authorization behavior.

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

## Historical compatibility and query performance

No event schema version, migration, new outcome, permission, endpoint, or event action was introduced. Action codes, field names, JSON shapes, workflow references, sorting, and the append-only database contract remain unchanged. Existing onboarding workflow references are retained.

Strict validation applies to new writes. Historical events continue through the existing masked fallback: unknown action/resource pairs and undeclared fields remain searchable while values/reasons/references are hidden; unexpected minimized markers redact both values. Legacy fixtures are inserted through parameterized privileged test SQL, never through a production bypass.

The read SQL, projection width, cursor ordering, indexes, and migrations are unchanged from the staged read implementation. No per-event database queries or reflection were added. Catalog construction happens once; write validation and collection copying are proportional to the current payload size. The earlier 1M/10M benchmark results remain [historical read-adapter evidence](audit-read-api-evidence.md), not a performance rerun of this change.

## Implementation checklist

- [x] Move shared contracts/catalog/visibility primitives into the common Application audit boundary.
- [x] Register all existing module operations in one immutable catalog with startup definition checks.
- [x] Add typed field encoders and module factories preserving stored formats and minimization.
- [x] Route every production success/denial producer through the Application gateway and canonical metadata.
- [x] Split validated persistence into `IAuditEventWriter` without moving transaction/retry/business policy.
- [x] Validate fixed versus conditional field sets, metadata, denial shape, and value encoding before persistence.
- [x] Freeze private copies of changes and actor access snapshots before passing them to the writer.
- [x] Preserve unknown-history read fallback using privileged test-only fixtures.
- [x] Add guard, encoding, immutability, conditional producer, and real PostgreSQL rollback coverage.
- [x] Complete final regression and EF model verification; record results below.
- [x] Review final diff, document links, sensitive-data handling, and unchanged query/model artifacts.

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

Snapshot refactor verification on 2026-10-16:

| Gate | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 151 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 27 passed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | Blocked in shared setup: Aspire found Docker unhealthy; 124 cases reported failed before assertions, zero passed |
| `git diff --check` and working-file scope review | Passed; shared core, read SQL, HTTP endpoints, persistence configuration, and migrations unchanged by this refactor |

Unit coverage checks exact payloads through the gateway, fixed/conditional field emission, nullable clearing, raw-value comparison before minimization, and nested collection immutability. PostgreSQL producer coverage now includes nonnull address/description replacement (`set -> set`) and Floor changes/unchanged updates; it compiles but remains unverified in this run, along with the retained Access producer and rollback/denial tests. Rerun the Application functional command above when Docker is healthy. Existing staged changes were preserved; this refactor is uncommitted.

### Resource ownership refactor verification (2026-10-16)

The Property/Building/Floor ownership split was verified independently of the snapshot refactor above:

| Gate | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 169 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 27 passed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | Blocked in shared setup: Aspire found Docker unhealthy; 124 cases reported failed before assertions, zero passed |
| `git diff --check` and working-file scope review | Passed; Access/Users, shared validation/persistence, read SQL, HTTP endpoints, and migrations unchanged |

New table-driven tests cover all twelve hierarchy operation contracts, field/reason visibility, foreign-action rejection, unique catalog registration, filter options, and duplicate-provider rejection. Factory/gateway tests retain exact creation/status/update payloads, minimization, nullable clearing, and unchanged updates. PostgreSQL verification remains pending; rerun the Application functional command when Docker is healthy. Existing staged work was preserved, and the ownership split remains uncommitted.

## Verification evidence

Verified on 2026-10-14, sequentially by test project:

| Gate | Result |
| --- | --- |
| Release solution build | Passed; zero warnings/errors |
| Domain unit tests | 28 passed |
| Application unit tests | 144 passed |
| Infrastructure unit tests | 21 passed |
| Web functional tests | 27 passed |
| Application functional tests, real PostgreSQL | 120 passed |
| Infrastructure integration tests, real PostgreSQL | 13 passed; explicit 1M/10M benchmarks not selected |
| EF pending-model check | No changes since the last migration |
| Whitespace, new document links, query/model/index artifact comparison | Passed |

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build
git diff --check
git diff --exit-code -- src/Infrastructure/Auditing/AuditReadStore.cs src/Infrastructure/Data/Configurations/AuditEventConfiguration.cs src/Infrastructure/Data/Migrations
```

The EF command used process-local design-time connection metadata and did not connect to a production database. The PostgreSQL suites used real disposable Aspire/Docker databases.

New unit coverage verifies rejected metadata/field/value contracts, denial payloads, fixed versus conditional sets, required lifecycle/account reasons, immutable snapshots, nullable business values, and exact encodings. New PostgreSQL tests exercise all five conditional Property update branches and invalid-audit rollback across Property creation, account deactivation, and role creation with no denial recursion. Existing regression tests continue to cover bootstrap, denied writes, business transactions, Identity rollback, scoped/masked history, concurrency, append-only protection, and HTTP/OpenAPI contracts.

Large-volume benchmark execution is separate and was not repeated. Production deployment and frontend integration are outside this implementation. Pre-existing staged work was preserved; this follow-up remains unstaged.
