# AutoMapper adoption — implementation checklist

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Completed for the recorded scope. Use current guidance from the [documentation index](../../README.md); deferred checks remain deferred. Historical execution records below were not rerun.

- **Created:** 2026-10-16
- **Status:** AM-0 through AM-6 complete and locally verified on 2026-10-16. All nine inventoried mapping pairs use module-owned profiles. Consolidated gates passed 439 tests; real-license acceptance remains a deferred external follow-up.
- **Agreed scope:** All suitable existing DTO conversions across Application, Infrastructure, and Web.
- **Purpose:** Centralize mechanical mappings in module-owned profiles while preserving business behavior, query efficiency, and existing contracts.

## 1. Authority and implementation boundaries

Follow [AGENTS.md](../../../AGENTS.md), the [coding standard](../../development/coding-standard.md), and the relevant requirements in `BHMS_Specifications`. This is an internal refactor, not a change to business requirements.

Preserve the current [DEC-074 authorization model](../../integration/access/property-authorization.md), [API error contract](../../integration/api-error-contract.md), [pagination contract](../../integration/pagination.md), [audit core](../../architecture/audit-core-implementation.md), and [audit visibility policy](../../architecture/audit-visibility-policy.md).

### Agreed defaults

| Decision | Implementation default |
| --- | --- |
| Package | Pin `AutoMapper` 16.2.0 through `Directory.Packages.props`; retain `net10.0` |
| Dependency boundary | Direct package references in Application, Infrastructure, and Web; none in Domain |
| Configuration | One `AddAutoMapper` registration at the Web composition root |
| Discovery | Scan only the Application, Infrastructure, and Web assemblies |
| Profile ownership | Profiles live beside their owning modules; no global business-mapping profile |
| DTO construction | Convention-based matching with explicit constructor mapping for differing record parameters |
| Runtime conversion | Inject `IMapper`; map responses at the existing return points |
| Query conversion | Use `ProjectTo<T>()` after scope, filters, ordering, and paging |
| Validation | Validate the combined configuration before database initialization and request handling |
| License | Optional secret-backed configuration now; actual key supplied later |
| Compatibility | No endpoint, DTO schema, persisted audit, authorization, or database-model changes |

Do not add reverse mappings into entities, generic mapper wrappers, `IMapFrom<T>` conventions, request-to-entity mappings, runtime map creation, or broad assembly discovery. Keep domain creation and state transitions in their existing factories and methods.

### Current baseline

Observed during analysis in this chat on 2026-10-16, before implementation:

| Check | Observed result |
| --- | --- |
| Git working tree | Clean |
| Release solution build | Passed; 0 warnings, 0 errors |
| Application unit tests | 195 passed |
| Infrastructure unit tests | 21 passed |
| Web functional tests | 27 passed |
| Docker availability | Docker server responded; this does not prove PostgreSQL test execution |
| AutoMapper configuration and provider behavior | Not implemented or verified |
| PostgreSQL regression tests for this refactor | Not run |

These are pre-change results. Do not use them as acceptance evidence for the migration.

### AM-0 compatibility record — refreshed 2026-10-16

The pre-implementation working tree contained the previously requested README link and this
untracked checklist. Both were preserved. A fresh pre-change Release build passed with zero
warnings/errors. The nine source/destination pairs above still match the current implementation.

| Existing contract | Locked behavior for subsequent checkpoints |
| --- | --- |
| Property detail/create/update and list | `Id`, `Code`, `Name`, nullable `Address`/`Description`, `Status`, `Version`; detail/update retain the existing `CreatePropertyResult` type |
| Property lifecycle | `Id`, `Code`, `Status`, `Version` |
| Building | `Id`, `PropertyId`, `Code`, `Name`, `Status`, `Version` |
| Floor | `Id`, `PropertyId`, `BuildingId`, `Code`, `Name`, nullable `DisplayOrder`, `Status`, `Version` |
| Codes/status/versions | `BusinessCode.Value`; `active`/`inactive` via the existing helper, which rejects unknown enum values; current `uint` database version at the existing return point |
| Account snapshot | `Id`, `LoginIdentifier`, `DisplayName`, `IsActive`, `AccessVersion`, nullable creation/modification timestamps and actor IDs; login is `UserName ?? Email ?? Id.ToString("D")`, display name is `DisplayName ?? login` |
| Audit summary | `Id`, `OccurredAtUtc`, `ActorKind`, `ActorId`, `Action`, `ResourceType`, `ResourceId`, `PropertyId`, `ResourceReference`, `Outcome`, `ReasonCode`, `WorkflowReference`; existing nullability and masking remain authoritative |
| Actor and capability metadata | Actor: `Id`, `DisplayName ?? ""`, `IsActive`; capability: `Key`, `Module`, `Action`, catalog-derived `PropertyEligible` |
| Page-number pagination | Defaults 1/20, maximum size 100; validate before I/O; scoped count before page; deterministic ordering; separate count/items reads; overflow rejected; empty out-of-range pages |
| Audit pagination and visibility | Existing cursor/tie ordering and `limit + 1`; `AuditReadProjector` masks summaries/details using the current reader; raw stored detail is never an HTTP DTO |

Direct construction sites to update in later checkpoints were identified in the Property
functional fixtures `CreatePropertyTests`, `PropertyManagementAuthorizationTests`,
`BuildingHierarchyTests`, `BuildingRollbackTests`, `HierarchyConcurrencyTests`, and
`FloorHierarchyTests`, plus the Infrastructure fixtures `AuditReadAdapterTests` and
`AuditReadBenchmarkTests`. No constructor changes are required for AM-0/AM-1.

No endpoint, business, schema, migration, or persisted audit change is needed. Existing audit
snapshots, scope decisions, domain methods, and explicit multi-source constructions remain intact.

## 2. Mapping inventory

The following nine source/destination pairs are the migration scope. Preserve the existing DTO types and names, including `CreatePropertyResult` being reused by read/update workflows.

| Owning profile | Source → destination | Consumers and important rules |
| --- | --- | --- |
| Application: `Properties/Mapping/PropertyMappingProfile` | `Property` → `CreatePropertyResult` | Create, update, and detail; `Code.Value`, canonical status, nullable address/description, persisted version |
| Same | `Property` → `PropertyListItem` | Scoped property list; identical field semantics to the current projection |
| Same | `Property` → `PropertyStatusResult` | Lifecycle response; current code, canonical status, persisted version |
| Application: `Properties/Hierarchy/Buildings/Mapping/BuildingMappingProfile` | `Building` → `BuildingDto` | Create, update, lifecycle, list, and detail; preserve Property ID and version |
| Application: `Properties/Hierarchy/Floors/Mapping/FloorMappingProfile` | `Floor` → `FloorDto` | Create, update, lifecycle, list, and detail; preserve Property/Building IDs, nullable display order, and version |
| Infrastructure: `Identity/Mapping/IdentityMappingProfile` | `ApplicationUser` → `UserAccountSnapshot` | Account reads; preserve login/display-name fallback and all account metadata |
| Infrastructure: `Auditing/Mapping/AuditReadMappingProfile` | `AuditEvent` → `AuditSummary` | Event-list projection and the summary inside stored detail; retain Application masking afterward |
| Same | `ApplicationUser` → `AuditActorItem` | Scoped actor directory; preserve `DisplayName ?? ""` and existing cursor ordering |
| Web: `Mapping/CapabilityMappingProfile` | `CapabilityDefinition` → `CapabilityAccessItem` | Capability metadata endpoint; delegate eligibility calculation to `CapabilityCatalog.IsPropertyEligible` |

### Constructions that remain explicit

- `Property.Create`, `Building.Create`, `Floor.Create`, update/status methods, Identity writes, and concurrency checks.
- `UserAccountDocument`, `CurrentUserResponse`, `RoleAccessDocument`, `UserAccessDocument`, and `PropertyAccess`: these assemble multiple sources or policy-derived values. Do not introduce intermediate wrapper types merely to route them through AutoMapper.
- `AccessUserItem` queries: retain their protected-Owner calculation and scoped SQL projection.
- Audit producers, immutable before/after snapshots, field-change factories, JSON reconstruction of `AuditStoredDetail`, and `AuditReadProjector` masking.
- HTTP request binding, command construction, semantic-error-to-HTTP mapping, and pagination/cursor response envelopes.

An explicit construction is acceptable when it expresses policy or composition. Completion means migrating the inventory above, not removing every `new` or `Select` expression.

## 3. Delivery checkpoints

Execute in order: **AM-0 → AM-1 → AM-2 → AM-3 → AM-4 → AM-5 → AM-6**. Add focused coverage with each implementation checkpoint.

| Checkpoint | Deliverable | Status |
| --- | --- | --- |
| AM-0 | Refresh baseline and lock compatibility | Verified 2026-10-16 |
| AM-1 | Package, registration, and optional license configuration | Verified 2026-10-16 |
| AM-2 | Application profiles and command responses | Verified 2026-10-16 |
| AM-3 | Shared projected pagination and hierarchy reads | Verified 2026-10-16 |
| AM-4 | Infrastructure and Web mappings | Verified 2026-10-16 |
| AM-5 | Contract and PostgreSQL verification | Verified 2026-10-16 |
| AM-6 | Documentation, evidence, and final diff review | Complete 2026-10-16 |

### AM-0 — Refresh baseline and lock compatibility

- [x] Inspect `git status --short` and preserve unrelated work; re-read repository instructions before implementation.
- [x] Recheck the mapping inventory against current source and identify all affected constructor call sites in tests.
- [x] Record the current response fields, status values, fallback rules, pagination semantics, and audit masking paths.
- [x] Confirm that no business-contract or schema change is needed. Stop and document any conflict with the agreed scope before expanding it.

**Exit evidence:** Current inventory and compatibility expectations are confirmed; unrelated changes are identified.

### AM-1 — Package, registration, and license configuration

- [x] Add central `AutoMapper` version 16.2.0 and direct references in Application, Infrastructure, and Web. Use the main package's built-in DI integration.
- [x] Add `AddMappingServices(this IHostApplicationBuilder builder)` in the Web composition boundary and invoke it once during normal service registration.
- [x] Scan the three explicitly selected assemblies using marker types; do not register AutoMapper separately in Application or Infrastructure service registration.
- [x] Configure public destination constructors only, preserving record constructor mapping.
- [x] Read `AutoMapper:LicenseKey`; assign `cfg.LicenseKey` only when the value is nonblank. Keep the key out of tracked configuration, logs, exceptions, and test evidence.
- [x] Retain AutoMapper's standard license diagnostics. Do not add a missing-license startup rejection or suppress its log category.
- [x] After `builder.Build()`, resolve `AutoMapper.IConfigurationProvider` and call `AssertConfigurationIsValid()` before migration/seeding and request handling.
- [x] Add focused registration tests proving one shared configuration, profile discovery, invalid-configuration rejection, and startup without a supplied key.

**Exit evidence:** Registration selects the Application, Infrastructure, and Web assemblies using
`IApplicationDbContext`, `ApplicationDbContext`, and `Program` as markers. Ten new Web tests cover
null/empty/blank application keys, synthetic-key forwarding without license validation, shared
configuration across scopes, exclusion of test-assembly profiles, explicitly registered profile
mapping, public-only constructors, successful no-key HTTP startup, and invalid mapping rejection
before Development database initialization. At AM-1, production module profiles were intentionally
absent. AM-2 adds and verifies the three Application profiles; Infrastructure/Web profiles remain AM-4 work.

#### Restore prerequisites discovered during AM-1

The first normal restore failed with `NU1100` because the machine-wide source mapping allowed
only a small package list and excluded AutoMapper. Repository-local `NuGet.Config` now maps all
packages to the official `nuget.org` source, replacing inherited mappings for this repository.
The user's machine-wide configuration was not modified.

The refreshed advisory feed also rejected existing dependency versions under warnings-as-errors:

- `MessagePack`: 2.5.301 → 2.5.303, the patched 2.x release for [GHSA-qhrr-8q5h-9q3h](https://github.com/advisories/GHSA-qhrr-8q5h-9q3h).
- `System.Security.Cryptography.Xml`: 10.0.10 → 10.0.13, addressing the reported [XML advisories](https://github.com/advisories/GHSA-7hqp-7c5m-4vq6).
- `System.Security.Cryptography.Pkcs`: pin 10.0.13 centrally and reference it in Web for the vulnerable transitive build-tool dependency, addressing [GHSA-846f-f764-76mx](https://github.com/advisories/GHSA-846f-f764-76mx). The Web SDK prunes the indirect Xml package, so its Pkcs version otherwise remains 10.0.1 despite the Xml update.

These are narrowly scoped restore prerequisites. No audit/warning suppression was added, and
the final restore and Release build both pass. See the execution record for phase-specific proof.

### AM-2 — Application profiles and command responses

- [x] Add the Property, Building, and Floor profiles covering the five Application mapping pairs.
- [x] Map ordinary matching members by convention. Explicitly map `Code.Value` and status via the existing canonical conversion semantics, including record constructor parameters where necessary.
- [x] Preserve null values, `DisplayOrder`, authoritative resource relationships, and `uint Version` without conversion or defaults.
- [x] Inject `IMapper` into affected create/update/lifecycle handlers and replace only their DTO construction at the existing return points.
- [x] Preserve response mapping after persistence/commit; do not map a response early and return an outdated `xmin` version.
- [x] Keep domain methods, transaction boundaries, denied/success audit paths, and conflict classification intact.
- [x] Update direct handler construction in rollback, concurrency, and authorization tests using the real registered mapper; do not introduce production constructor overloads for tests.
- [x] Add unit tests for exact record values, both valid statuses, nullable values, hierarchy IDs, and supplied versions. Verify unknown-status behavior remains consistent with the existing conversion helper.

**Exit evidence:** Command responses retain their existing fields and values; audit and mutation orchestration remain explicit.

Three module-owned profiles now define the five Application pairs. All nine create/update/status
handlers inject `IMapper` and map after their existing persistence/commit steps. Direct handler
construction in six functional fixtures uses the real mapper resolved from the test host.
`PropertyMappingTests` adds 18 cases for independent profile validation, exact record values,
canonical active/inactive statuses, cleared optional fields, ancestor IDs, nonzero stored versions,
and rejection of unknown status values. The Web registration suite verifies discovery of all five
Application maps through production registration. Read handlers and pagination are unchanged.

### AM-3 — Projected pagination and Application reads

- [x] Add a `ToPagedResultAsync<TSource,TItem>` overload accepting `IPagedRequest`, `AutoMapper.IConfigurationProvider`, and `CancellationToken` on an `IOrderedQueryable<TSource>`.
- [x] Retain the existing expression-projection overload for policy-oriented queries and current callers.
- [x] Share a private paging core between both overloads: snapshot paging values, validate, count scoped/filtered rows, apply `Skip`/`Take`, project, and execute asynchronously.
- [x] Reject invalid page/size/offset values before any EF query executes. Preserve separate count/items reads, scoped totals, requested page values, and empty out-of-range pages.
- [x] Migrate Property, Building, and Floor list handlers to the configuration overload, specifying generic arguments explicitly where inference requires it.
- [x] Migrate their detail handlers to `ProjectTo<T>()` after all resource/scope predicates and before `SingleOrDefaultAsync`.
- [x] Retain `AsNoTracking`, ancestor existence checks, deterministic ordering, cancellation propagation, and current not-found behavior.
- [x] Test invalid paging through both overloads and mapping/projection parity for the five Application pairs.

**Exit evidence:** Shared pagination behavior is preserved; read handlers no longer repeat the inventoried DTO field lists.

All six Property/Building/Floor list/detail handlers now consume the Application profiles.
`PageRequestTests` exercises both overloads for invalid/overflowing offsets, post-validation
request copies, and cancellation before provider reads. Existing mapping cases now check
LINQ-to-Objects `Map`/`ProjectTo` parity for all five pairs; provider proof is separate.
`PropertyProjectionTests` adds four real-PostgreSQL parity cases covering both statuses and
present/cleared nullable fields across all five pairs, plus three SQL cases for bounded hierarchy
pages. The inspected and executed SQL retains predicates, ordering, LIMIT/OFFSET, excludes audit
metadata columns and relationship joins, and leaves no tracked entities. Existing endpoint tests
verify scoped totals, ordering, empty pages, not-found/error contracts, and OpenAPI.

### AM-4 — Infrastructure and Web mappings

- [x] Add Identity, Audit-read, and Web capability profiles for the remaining four mapping pairs.
- [x] Project account reads to `UserAccountSnapshot` without changing not-found behavior or write handling.
- [x] Preserve account login fallback exactly: `UserName ?? Email ?? Id.ToString("D")`; display-name fallback is `DisplayName ?? login`. Empty strings remain empty strings.
- [x] Replace the Audit store's summary projection/compiled mapping with the shared profile: `ProjectTo<AuditSummary>()` for lists and `Map<AuditSummary>()` inside stored detail.
- [x] Project actor-directory rows to `AuditActorItem` after existing event-existence, scope, search, cursor, ordering, and `limit + 1` rules. Keep its empty-name fallback distinct from account display-name fallback.
- [x] Preserve JSON deserialization and reader-specific masking; never map `AuditStoredDetail` directly to `AuditDetail`.
- [x] Map capability metadata through the Web profile while retaining the existing access check and catalog eligibility helper.
- [x] Update direct construction of affected adapters in tests and add exact-value tests for fallbacks, nullable metadata, audit summary fields, actor names, and capability eligibility.

**Exit evidence:** All nine inventory pairs use their owning profiles; policy-oriented and multi-source constructions remain explicit.

`IdentityMappingProfile`, `AuditReadMappingProfile`, and `CapabilityMappingProfile` implement
the remaining four pairs. Account reads select snapshot fields without materializing Identity
credentials. Audit summaries/actors use `ProjectTo`, and only the summary inside stored detail
uses `Map`; JSON reconstruction, `AuditReadProjector`, scope checks, and cursor predicates are
unchanged. Capability metadata maps after the existing access check and calls the existing
catalog eligibility helper.

Sixteen new Infrastructure unit cases cover independent profile validation, seven null/empty
account fallbacks, nullable metadata/revisions/status, actor names, and complete summary metadata.
Four new Web cases cover production discovery, catalog values/order/eligibility, and unknown keys.
Nine new PostgreSQL functional cases verify the seven account fallbacks and narrow SQL, summary/detail
parity plus empty-name actor continuation, and Owner-success/staff-denial HTTP capability responses.
The direct Audit adapter and opt-in benchmark constructions share a real Infrastructure mapper,
validated during fixture setup before benchmark timing. No large-volume benchmark was rerun.

### AM-5 — Verification and acceptance

- [x] Restore dependencies and build the solution in Release with zero warnings/errors.
- [x] Validate each profile and the combined production configuration; test both `Map` and `ProjectTo` for pairs used in both modes.
- [x] Verify response values after create/update/lifecycle, including the current database-generated version.
- [x] Run existing Application and Infrastructure unit tests, Domain unit tests, and in-process Web functional tests sequentially.
- [x] Run focused real-PostgreSQL hierarchy, pagination, account, audit-read, authorization, concurrency, and rollback scenarios through the existing Aspire fixture.
- [x] Add projection-specific PostgreSQL cases for owned `BusinessCode`, canonical statuses, nullable fields, account fallbacks, and audit actor names where existing tests do not cover them.
- [x] Inspect generated SQL for representative hierarchy lists, account snapshots, audit summaries, and actors. Confirm narrow selected columns and database-side scope/filter/order/limits; no full-entity materialization or extra relationship queries.
- [x] Confirm list counts still apply scope/filters before paging and Audit cursors retain their existing order and `limit + 1` behavior.
- [x] Confirm audit summary/detail masking, unknown-field redaction, and protected Owner boundaries still pass.
- [x] Verify no-license startup and synthetic configuration forwarding. Do not claim real-license validation until a valid key is supplied.
- [x] Record exact commands, pass/fail/skip counts, and environment limitations in the execution record below.

**Exit evidence:** Focused behavior and HTTP contracts pass against the actual provider. AutoMapper configuration validation or LINQ-to-Objects projection alone does not establish PostgreSQL compatibility.

### AM-6 — Documentation and final review

- [x] Document adding a module-owned profile, registering a new assembly when needed, and choosing `Map` versus `ProjectTo` versus explicit policy composition.
- [x] Update [configuration and secrets](../../operations/configuration-and-secrets.md) with optional license setup; update [pagination guidance](../../integration/pagination.md) for the new overload.
- [x] Keep the root README link to this checklist current.
- [x] Review the inventory against migrated consumers and explain any deviation before marking its checkpoint complete.
- [x] Run `git diff --check` and inspect the diff for accidental secrets, generated artifacts, unrelated cleanup, contract changes, and unneeded dependencies.
- [x] Confirm no database migration or frontend contract update is required.
- [x] Update checkpoint status and evidence honestly. If PostgreSQL is blocked, leave AM-5 incomplete and record the exact blocker.

**Exit evidence:** Implementation is reviewable, evidence is recorded, and pending real-license validation is clearly separated from completed mapping acceptance.

The [AutoMapper contributor guide](../../development/automapper-guidance.md) now documents ownership, registration,
the nine implemented pairs, adding a module profile/new assembly, `Map` versus `ProjectTo` versus
explicit composition, provider tests, and license boundaries. The root README, coding standard,
configuration runbook, pagination guide, and testing strategy link to the appropriate guidance.

Final inventory review found no omitted pair or consumer. The only prerequisite adjustments are
the previously recorded AM-1 NuGet routing and security patches. Domain, authorization-policy,
audit production/masking, and migration files are unchanged. Routes and DTO fields remain the
same, so no database migration or frontend contract update is required. Existing staged and
unstaged work was preserved; no commit or staging operation was performed.

## 4. Verification commands and scenarios

Run from the repository root. Build once, then run test projects sequentially as described in the [testing strategy](../../development/testing-strategy.md).

```powershell
dotnet restore BHMS_Backend.slnx
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
```

Consolidated PostgreSQL regression selection for the complete mapping inventory and affected workflows:

```powershell
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter "FullyQualifiedName~Properties|FullyQualifiedName~InfrastructureProjectionTests|FullyQualifiedName~UserAccountTests|FullyQualifiedName~CapabilityAuthorizationTests|FullyQualifiedName~AuditReadTests|FullyQualifiedName~AuditContractTests|FullyQualifiedName~AccessAuditProducerTests"
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build --filter FullyQualifiedName~AuditQueriesShouldSeekInPostgresWithoutJsonCountsOrOffsets
```

Use the existing isolated Aspire/PostgreSQL test fixtures, not the personal Development database. No migration acceptance run is required unless implementation unexpectedly changes the model; such a change must first be reviewed as a scope deviation.

| Boundary | Minimum scenarios |
| --- | --- |
| Configuration | Combined profiles valid; invalid profile rejected; one shared configuration; missing key allowed |
| Structural mapping | Exact record members; active/inactive strings; null clearing; resource IDs; current versions |
| Account mapping | Null username/email/display name combinations; GUID fallback; empty strings; nullable timestamps/actor IDs |
| Pagination | Scoped totals; deterministic ordering; empty pages; invalid/overflow offsets rejected before I/O; cancellation forwarded |
| Provider projection | Owned code selection; matching `Map`/`ProjectTo` values; SQL scope and limits; narrow columns |
| Audit | Summary metadata; empty actor-name fallback; cursor ties; current-reader masking; no stored-detail leakage |
| Security and writes | Cross-Property denial; protected Owner behavior; stale-version conflict; rollback; unchanged audit payloads |
| HTTP | Existing JSON fields, canonical values, not-found behavior, stable errors, and OpenAPI response schemas |

## 5. License setup and evidence

When the key is available, configure it outside source control using the existing Web user-secret store:

```powershell
dotnet user-secrets set "AutoMapper:LicenseKey" "<license-key>" --project src/Web
```

`<license-key>` is a documentation placeholder; do not execute or commit it as a real key. Deployment may supply `AutoMapper__LicenseKey` through its secret mechanism. When no explicit key is set, AutoMapper 16.2.0 also supports its native `AUTOMAPPER_LICENSE_KEY` and `LUCKYPENNY_LICENSE_KEY` environment lookup. The latter must include AutoMapper; do not assume a MediatR-only key applies.

The migration can be developed and tested before the key is supplied. A missing key produces the library's warning without disabling mapping. This technical behavior does not establish eligibility for a particular license edition based on personal use.

- [ ] **Deferred external acceptance:** Configure the supplied key and confirm normal startup plus valid-license diagnostics. Record only the outcome, never the key or its contents.

### Execution record — AM-0/AM-1, 2026-10-16

The results below verify the mapping foundation and prerequisite dependency patches only.
They do not complete AM-5 or establish production DTO projection compatibility with PostgreSQL.

| Gate | Date / command or evidence | Result / limitation |
| --- | --- | --- |
| Dependency restore and Release build | `dotnet restore BHMS_Backend.slnx`; `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; final build 0 warnings, 0 errors; initial blockers and fixes recorded above |
| Domain unit tests | `dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build` | 28 passed |
| Application mapping/unit tests | `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 195 existing tests passed; production profiles deferred to AM-2 |
| Infrastructure mapping/unit tests | `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 21 existing tests passed; production profiles deferred to AM-4 |
| Web registration/functional tests | `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 37 passed, including 10 new mapping configuration cases |
| Focused PostgreSQL regression | Not run for AM-0/AM-1 | Pending AM-5; no DTO/query/schema changes in this slice |
| SQL projection inspection | No production projections added | Pending AM-3/AM-4/AM-5 |
| HTTP/OpenAPI compatibility | Existing in-process Web contract suite passed; endpoint/DTO source unchanged | PostgreSQL-backed response/projection evidence pending AM-5 |
| Diff review | `git diff --check`; source/dependency diff inspection | Passed; only foundation, prerequisite dependencies, tests, and related docs |
| Real-license validation | Awaiting user-supplied key | Deferred external acceptance |

### Execution record — AM-2, 2026-10-16

The AM-0/AM-1 record above is historical. These results verify Application command mappings;
they do not complete AM-3 query projections or the broader AM-5 acceptance gate.

| Gate | Command / evidence | Result |
| --- | --- | --- |
| Release build | `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| Application unit tests | `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 213 passed, including 18 new mapping cases |
| Web functional tests | `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 38 passed, including production discovery of all five Application maps |
| PostgreSQL Property regression | `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter FullyQualifiedName~Properties` | 52 passed; real Aspire/PostgreSQL fixture; covers responses/versions, authorization, lifecycle, rollback, concurrency, pagination, and OpenAPI |
| Diff review | `git diff --check`; handler/test/profile inspection | Passed; existing staged AM-0/AM-1 work preserved; AM-2 changes left unstaged |
| Provider projection / real license | No new query projections or supplied license | Still pending; no additional acceptance claimed |

### Execution record — AM-3, 2026-10-16

Earlier records remain historical. This slice verifies Application projections and both paging
overloads. Infrastructure/Web DTO migration, their SQL inspection, and the complete AM-5 gate
remain pending. No schema, authorization, audit cursor, or public response contract changed.

| Gate | Command / evidence | Result |
| --- | --- | --- |
| Release build | `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Final build passed; 0 warnings, 0 errors; initial misplaced test using directive corrected |
| Application unit tests | `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 213 passed; existing paging/mapping cases expanded for the new overload and projection parity |
| Infrastructure unit tests | `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 21 passed |
| Web functional tests | `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 38 passed |
| Focused PostgreSQL regression | Command below | 89 passed; includes 7 new projection cases, hierarchy/pagination, account workflows, and capability authorization |
| SQL/provider acceptance | `PropertyProjectionTests` | All five maps match materialized values; three hierarchy page queries inspected and executed without metadata overfetch, joins, or entity tracking |
| Diff review | `git diff --check`; query/helper/test diff inspection | Passed; previously staged AM-0 through AM-2 work preserved; AM-3 changes left unstaged |
| Real-license validation | No supplied key | Still pending |

```powershell
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter "FullyQualifiedName~Properties|FullyQualifiedName~UserAccountTests|FullyQualifiedName~CapabilityAuthorizationTests"
```

### Execution record — AM-4, 2026-10-16

This records the remaining DTO migration and focused adapter/HTTP regression evidence. It does
not complete the consolidated AM-5 gate or claim new 1M/10M performance evidence. Existing staged
AM-0 through AM-2 work and unstaged AM-3 work were preserved; AM-4 changes remain unstaged.

| Gate | Command / evidence | Result |
| --- | --- | --- |
| Release build | `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| Application unit tests | `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 213 passed |
| Infrastructure unit tests | `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 37 passed, including 16 new mapping cases |
| Web functional tests | `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 42 passed, including 4 new configuration/capability cases |
| Focused PostgreSQL functional regression | First command below | 60 passed, including 9 new adapter/HTTP projection cases |
| PostgreSQL Audit seek regression | Second command below | 1 passed; real PostgreSQL seeks without JSON payload selection, exact counts, or offsets |
| SQL and contracts | `InfrastructureProjectionTests`, existing Audit/account/capability fixtures | Credential columns excluded from account reads; stored payload columns excluded from summaries; inactive/empty-name actors and cursor continuation preserved; detail reconstruction and reader masking pass |
| Diff review | `git diff --check`; adapter/profile/test inspection | Passed; no schema, endpoint payload, audit-write, masking, or authorization-policy changes |
| Large-volume benchmark / real license | Constructor adapted; no benchmark run or supplied key | No new performance or valid-license acceptance claimed |

```powershell
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter "FullyQualifiedName~InfrastructureProjectionTests|FullyQualifiedName~UserAccountTests|FullyQualifiedName~CapabilityAuthorizationTests|FullyQualifiedName~AuditReadTests|FullyQualifiedName~AuditContractTests|FullyQualifiedName~AccessAuditProducerTests"
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build --filter FullyQualifiedName~AuditQueriesShouldSeekInPostgresWithoutJsonCountsOrOffsets
```

### Consolidated acceptance — AM-5/AM-6, 2026-10-16

This fresh run supersedes earlier phase counts for acceptance of the completed mapping scope.
It uses the existing isolated Aspire/PostgreSQL fixtures, not the personal Development database.

| Gate | Exact command / evidence | Passed | Failed | Skipped |
| --- | --- | ---: | ---: | ---: |
| Restore | `dotnet restore BHMS_Backend.slnx` | Up-to-date / successful | 0 | — |
| Release build | `dotnet build BHMS_Backend.slnx -c Release --no-restore` | 0 warnings, 0 errors | 0 | — |
| Domain unit tests | `dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build` | 28 | 0 | 0 |
| Application unit tests | `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 213 | 0 | 0 |
| Infrastructure unit tests | `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 37 | 0 | 0 |
| Web functional tests | `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 43 | 0 | 0 |
| Selected Application functional tests | Consolidated filter in section 4 | 117 | 0 | 0 |
| Infrastructure Audit seek test | Seek filter in section 4 | 1 | 0 | 0 |
| **Total executed tests** | Six sequential test gates | **439** | **0** | **0** |

All six profiles validate independently and through the combined production configuration.
AM-5 added the independent Web capability-profile validation case; existing exact-value,
runtime/projection parity, HTTP/OpenAPI, current-version, authorization, rollback, concurrency,
and masking tests provide the remaining acceptance evidence. Both pagination overloads retain
guard and cancellation coverage. Real-provider cases execute the inspected SQL for hierarchy
pages, account snapshots, audit summaries, and actors, with the expected scope, field selection,
ordering, paging, and cursor behavior.

`git diff --check` and `git diff HEAD --check` passed. Review covered tracked and untracked
mapping/profile/test/doc changes, local Markdown links, and the dependency prerequisites. No
unexpected generated artifacts or private-key/token-pattern candidates were found. This review
does not replace the repository's normal future review of new response fields or dependencies.

**Evidence limits and outstanding follow-up:**

- These are local, scoped acceptance gates. The Application functional filter and Infrastructure
  seek filter are recorded explicitly; unselected integration/migration cases were not rerun.
- PostgreSQL was available and selected tests reached their assertions; no infrastructure blocker remains.
- The 1M/10M benchmarks were not rerun. Their fixture was adapted and compiled, with mapper
  configuration initialized before test bodies; no new scale/performance result is claimed.
- No schema or HTTP contract change occurred. No deployment, frontend change, or generated-client
  regeneration was performed.
- Real-license validation remains the single unchecked external acceptance item in section 5.
  No-key startup and synthetic configuration forwarding passed; no real key was supplied or stored.

### Upstream references

- [AutoMapper 16.2.0 package](https://www.nuget.org/packages/AutoMapper/16.2.0)
- [Dependency injection](https://docs.automapper.io/en/stable/Dependency-injection.html)
- [Constructor and record mapping](https://docs.automapper.io/en/stable/Construction.html)
- [Queryable extensions and provider limitations](https://docs.automapper.io/en/stable/Queryable-Extensions.html)
- [License configuration and diagnostics](https://docs.automapper.io/en/stable/License-configuration.html)

Version and license behavior were checked during analysis on 2026-10-16. The package version above is the agreed pin; the upstream stable documentation may evolve independently.
