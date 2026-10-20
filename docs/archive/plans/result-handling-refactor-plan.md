# Backend result and data contract refactor — implementation checklist

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Completed for the recorded scope. Use current guidance from the [documentation index](../../README.md); deferred checks remain deferred. Historical execution records below were not rerun.

- **Created:** 2026-10-17
- **Status:** C0–C2 complete on 2026-10-17; C3–C5 complete on 2026-10-19. Consolidated Release and PostgreSQL acceptance passed.
- **Coverage:** Properties, Buildings, Floors, Users, Access administration, and Audit reads.
- **Purpose:** Standardize successful payloads, expected failures, and interactions between layers while preserving the established business boundaries.
- **Execution rule:** Complete checkpoints C0–C5 in order. Mark acceptance complete only when its required evidence exists.

## 1. Authority and agreed decisions

Follow [AGENTS.md](../../../AGENTS.md), the [coding standard](../../development/coding-standard.md), the relevant `BHMS_Specifications` requirements, and DEC-074. This plan changes internal contracts and the explicitly listed failure classifications; it does not introduce new business operations or permissions.

Related contracts:

- [API Problem Details](../../integration/api-error-contract.md)
- [Audit foundation](../../architecture/audit-core-implementation.md) and [audit core](../../architecture/audit-core-implementation.md)
- [Audit read API](../../integration/audit/audit-read-api-contract.md) and [visibility policy](../../architecture/audit-visibility-policy.md)
- [Account management](../../integration/users/user-account-management.md) and [capability authorization](../../integration/access/property-authorization.md)
- [Pagination](../../integration/pagination.md), [AutoMapper guidance](../../development/automapper-guidance.md), and [testing strategy](../../development/testing-strategy.md)

| Decision | Agreed implementation |
| --- | --- |
| Coverage | Full backend convention, including DTO naming and separate Web Request/Response models |
| Expected failures | Internal `Result`/`Result<T>` at use-case and appropriate adapter boundaries |
| External errors | Existing Problem Details contract; no Result or success envelope over HTTP |
| Behavior corrections | Classification and denied-audit corrections in section 4 are included |
| Retry behavior | Preserve documented per-module policies |
| Compatibility | Preserve routes, JSON fields/nullability, success statuses, and Location headers. OpenAPI uses Web contract names. |
| Mapping | Reuse module-owned AutoMapper profiles for mechanical conversion |
| Architecture | Retain current projects, EF Core, specialized stores, and transaction owners |
| Database | No model change or migration is expected |
| Delivery | Incremental checkpoints with separate source, unit, HTTP, and PostgreSQL evidence |

### Boundaries

- Preserve capability plus resource-scope checks, hidden-resource behavior, protected Owner rules, optimistic concurrency, and session invalidation.
- Preserve existing successful/persisted audit payloads, masking, append-only enforcement, and historical records.
- Preserve numbered pagination and protected Audit cursors as distinct contracts.
- Retain Access's direct Application-port invocation; the shared outcome convention must cover it without forcing a MediatR migration.
- Do not add a new project, generic repository, universal transaction pipeline, third-party Result package, new endpoints, or frontend changes.
- Retain framework-owned authentication token contracts. Business Request/Response separation does not require replacing SignInManager or bearer middleware.

## 2. Target contracts and ownership

### 2.1 Application outcomes

- [x] Introduce sealed, immutable `Result` and `Result<T>` under `Application/Common/Results`.
- [x] Use private constructors and explicit success/failure factories. Success cannot contain an error; failure must contain an error and cannot expose a successful value.
- [x] Expose `IsSuccess`, `IsFailure`, and state-appropriate `Value`/`Error` access. Invalid access is a programming error.
- [x] Add a common read-only outcome interface for observability and a generic interface with a typed failure factory for pipeline behaviors.
- [x] Define immutable `ApplicationError` with `Kind`, safe message, field errors, optional `CurrentVersion`, and optional `DenialReasonCode`.
- [x] Defensively copy field-error collections and prevent callers from mutating an outcome after construction.
- [x] Define error kinds: Validation, Unauthenticated, Forbidden, NotFound, Duplicate, Lifecycle, and Concurrency.
- [x] Keep error factories beside their owning modules. Classify errors at the decision point; never infer categories or audit reasons from message wording or field-name heuristics.
- [x] Keep HTTP status codes, ASP.NET types, exceptions, provider details, and arbitrary metadata bags out of Application errors.

Target signatures:

```csharp
IRequest<Result<PropertyDto>>
IRequest<Result<PagedResult<PropertySummaryDto>>>
IRequest<Result> // Operation with no successful payload.
```

The examples describe internal contracts only. A successful `Result` without a payload maps to the endpoint's existing HTTP behavior; it does not automatically imply HTTP 204.

### 2.2 Domain and Infrastructure

- [x] Change Property, Building, and Floor lifecycle methods to return a Domain-owned `LifecycleTransitionOutcome` with `Succeeded` and `InvalidCurrentState` values.
- [x] Leave state unchanged when a transition is rejected. Translate the Domain outcome into the module's Application error.
- [x] Retain constructor/value-object guards and broken invariants as exceptions. Domain must not reference Application Result types.
- [x] Translate recognized Identity errors and named database constraints at the adapter/coordinator boundary that understands them.
- [x] Keep unknown provider failures, audit-contract violations, programming errors, and cancellation exceptional.
- [x] Retain meaningful internal values such as nullable snapshots, predicates, `PropertyScope`, and stored audit documents. Do not mechanically wrap every method in Result.

### 2.3 DTOs, Web contracts, and mapping

- [x] Name successful Application payloads `<Resource>Dto`, `<Resource>SummaryDto`, or `<Resource><Purpose>Dto`.
- [x] Replace payload names such as `CreatePropertyResult`, `PropertyStatusResult`, and `UserAccountDocument` in Application consumers with the corresponding DTO convention.
- [x] Keep semantic internal names such as `UserAccountSnapshot`, `AuditStoredDetail`, and `PropertyScope`.
- [x] Introduce Web-owned `<Action><Resource>Request`, `<Resource>Response`, and purpose-specific Response types, including nested account input models.
- [x] Map Web requests to commands/port arguments and Application DTOs to Web responses. Do not serialize entities, snapshots, stored audit detail, or Result wrappers.
- [x] Preserve incoming JSON structure and field errors, including existing casing and nullability.
- [x] Reuse AutoMapper profiles for mechanical DTO/Response conversion; update projection consumers and configuration tests when DTO types change.
- [x] Keep entity creation/mutation, authorization, audit snapshots, and reader-specific masking explicit. Map Audit responses only after masking.
- [x] Preserve existing OpenAPI identifiers through an explicit schema-alias map recorded against the C0 baseline, including nested and paginated schemas.

### 2.4 Pipeline and pagination

- [x] Retain pipeline order: logging → authorization → validation → handler.
- [x] Make authorization and validation return typed failures for migrated use cases while preserving authorization-before-validation behavior.
- [x] Record returned failure outcomes as `Rejected`; exceptions remain `Failed`, and caller-requested cancellation remains `Canceled`.
- [x] Keep `PagedResult<T>` and `AuditPage<T>` as established pagination carriers.
- [x] Change `PagedQuery<TItem>` to produce `Result<PagedResult<TItem>>` and update numbered-query handlers and their consumers together.
- [x] Make pagination helper validation return a failure before database execution; retain validation of the execution-time paging snapshot.
- [x] Preserve Access's camel-case pagination field errors and existing MediatR validation field names.
- [x] Preserve scope/filter-before-count/page, unique ordering, overflow checks, empty pages, and separate count/item reads.
- [x] Preserve Audit cursor protection, reader/revision binding, effective dates, limits, and no-total semantics.

## 3. Transaction, audit, and retry rules

| Outcome | Required execution behavior |
| --- | --- |
| Success | Persist and commit business changes and required success audit atomically |
| Expected business/security rejection | Stop execution; roll back and dispose the transaction; clear tracking where required; append the required minimized denial once through the independent audit context |
| Malformed input after successful authorization | Return field errors before mutation; no business writes or denied audit |
| Retryable database failure | Roll back, reset tracking, and retry only under the existing module policy |
| Unexpected failure | Roll back and propagate to centralized safe error handling |
| Cancellation | Preserve cancellation semantics; do not return a business rejection |
| Denied-audit persistence failure | Keep business changes rolled back and propagate the audit failure |

- [x] Update transaction coordinators to inspect Result before their final SaveChanges/Commit. Returning `Result.Failure` must never reach a success commit.
- [x] Preserve rollback of intermediate Identity/EF saves performed within an existing transaction.
- [x] Authorization owns pre-handler denials. Mutation coordinators own rejections inside their transactions. No second layer repeats the same denied event.
- [x] Read queries and malformed input acquire no new denied-audit behavior.
- [x] Required denied events use explicit module reasons and safe actor/resource metadata; errors do not carry raw requests, credentials, or provider exceptions.
- [x] Add no automatic business-denial audit for serialization/deadlock exhaustion.

### Preserved retry policies

| Module | Policy |
| --- | --- |
| Users/accounts | Up to three serialization/deadlock attempts; exhausted infrastructure failures propagate without denied audit |
| Access | Existing retry count and final concurrency response; exhaustion does not become a business-denial audit |
| Properties/hierarchy | Existing serialization-to-concurrency mapping without introducing automatic retries |

## 4. Intentional classification and audit corrections

These corrections are authorized scope. Record before/after behavior and dedicated tests; other business rules and HTTP classifications remain unchanged.

| Scenario | Target HTTP classification | Target audit behavior |
| --- | --- | --- |
| Malformed input after successful authorization | 400 `validation_failed` with existing field keys | No denied event |
| Missing capability or required global scope | Preserve 403 `forbidden` | Existing `access.missing_capability` or `access.global_property_scope_required` |
| Direct self-change or delegate role edit changing the acting delegate's access | Preserve 403 `forbidden` | Existing `access.self_assignment` |
| Protected target access or grant beyond actor authority | Preserve 403 `forbidden` | Existing `access.protected_owner` or `access.grant_beyond_actor` |
| Unknown or ineligible capability | Preserve 400 `validation_failed` | Explicit existing unknown-capability, protected-boundary, or invalid-assignment reason at the rejecting guard |
| Last active Owner removal | 409 `lifecycle_conflict` | Existing `access.last_active_owner` |
| Invalid protected-Owner state | 409 `lifecycle_conflict` | Existing `access.protected_owner` |
| Duplicate Property-role name | 409 `duplicate_resource` | New `access.duplicate_role` |
| Stale Access/role revision or optimistic concurrency rejection | 409 `concurrency_conflict`; safe current version only after authorized resolution | New `access.concurrency_conflict` |
| Missing or intentionally hidden resource | Preserve indistinguishable 404 `resource_not_found` | Existing target-not-found reason only where the mutation requires a denial |
| Identity credential, duplicate-login, and account revision rejection | Existing classifications | Existing distinct Identity reasons |
| Denied-audit write failure | Safe unexpected-error contract | Propagate failure; never pretend a required denial was durably recorded |

- [x] Add and document `access.duplicate_role` and `access.concurrency_conflict` without rewriting existing audit records.
- [x] Update audit metadata/filter support so historical and new codes remain searchable and displayable.
- [x] Distinguish `DuplicateRoleName` and the named role uniqueness constraint from ordinary Identity validation. Unknown database failures must not become duplicates.
- [x] Preserve invalid-name validation as 400; do not classify every failed role creation as a duplicate.
- [x] Return specific module errors at the actual rejecting guard rather than mapping every Access validation/forbidden failure to one generic reason.
- [x] Keep retry exhaustion separate from stale-revision/optimistic-concurrency business rejection, even when Access returns the same public concurrency code.

## 5. Ordered implementation checkpoints

### C0 — Baseline and contract record

- [x] Refresh Git status and preserve unrelated edits before implementation.
- [x] Inventory current business endpoint inputs, outputs, status codes, Location headers, field errors, and OpenAPI identifiers.
- [x] Inventory handler/port return types, legacy exception consumers, transaction owners, audit owners, and retry behavior.
- [x] Record the section 4 before/after matrix, including exact capability guard classification and audit reasons.
- [x] Record mappings from existing payloads/schema identifiers to new DTO/Response types, including generic and nested models.
- [x] Run and record the baseline build and affected suites; distinguish pre-existing failures from refactor failures.
- [x] Update current contributor/API/audit guidance to describe the transition and the authorized corrections; retain historical evidence as historical.

**Acceptance**

- [x] Every in-scope endpoint has a named input/output/failure contract and an owning verification boundary.
- [x] Compatibility aliases and intended behavior changes are recorded before type renaming or exception removal.

### C1 — Shared outcomes and compatibility

- [x] Implement the shared contracts in section 2.1 and focused invariant tests.
- [x] Add central outcome-to-Problem-Details mapping that reuses existing default codes, titles, trace IDs, field errors, and version metadata.
- [x] Add result-aware observability without logging payloads or errors wholesale.
- [x] Add a constrained compatibility behavior for migrated Result requests: convert only recognized legacy semantic exceptions with the typed failure factory.
- [x] Retain legacy exception handling for unmigrated consumers and unexpected failures. Do not catch arbitrary exceptions into Result.
- [x] Verify DI closes the constrained pipeline behavior correctly and preserves logging/authorization/validation order.

**Acceptance**

- [x] Legacy and outcome paths produce equivalent Problem Details for unchanged cases.
- [x] Returned failures are logged as rejections; unexpected failures and cancellation retain their classifications.

### C2 — Properties, Buildings, and Floors

- [x] Implement Domain lifecycle outcomes and remove broad lifecycle `InvalidOperationException` translation.
- [x] Migrate commands, queries, DTOs, projection profiles, and Web Request/Response contracts.
- [x] Migrate numbered-query base/helper signatures and update all affected callers; use temporary adapters for later-checkpoint consumers when required to keep the solution buildable.
- [x] Update each mutation owner to handle rejection outcomes before commit and preserve denied-audit ownership.
- [x] Preserve scope hiding, ancestor/descendant checks, stale/no-op concurrency checks, and serialization handling.
- [x] Add schema aliases and contract tests before removing old transport-visible types.

**Acceptance**

- [x] Successful contracts and OpenAPI identifiers match C0.
- [x] Rejected transitions and stale versions cannot commit business changes or success audits.
- [x] PostgreSQL rollback, duplicate-race, hierarchy-concurrency, and pagination checks pass.

### C3 — Users and Identity

- [x] Migrate account DTOs, nested Web inputs, responses, handlers, and test clients.
- [x] Migrate Identity translation and account-store mutation outcomes; preserve nullable snapshot reads and meaningful predicates.
- [x] Make `UserAccountMutationRunner` outcome-aware while retaining ordered locks, tracking reset, and retry policy.
- [x] Preserve generated account identity across retries, password handling, session invalidation, and credential-safe metadata.
- [x] Replace field-name-based audit inference with explicit account/Identity error definitions.

**Acceptance**

- [x] Malformed requests produce field errors without writes or denied events.
- [x] Credential, duplicate, revision, self-change, and Owner denials retain accurate audit reasons.
- [x] Intermediate-save rollback, account races, exhausted retries, and schema compatibility pass.

### C4 — Access administration

- [x] Migrate appropriate Access port outcomes, DTOs, direct Web callers, and transport models.
- [x] Separate input validation from security/state guards and apply the section 4 corrections.
- [x] Make the Access mutation coordinator outcome-aware; preserve transaction isolation, locks, invalidation, and retry policy.
- [x] Translate role Identity errors and the named role constraint precisely, including concurrent duplicate creation.
- [x] Move role relationship/ownership rejection out of endpoint-local exception handling into the owning Application-port operation while preserving resource hiding and authorization order.
- [x] Document intended HTTP changes and additive audit reason codes.

**Acceptance**

- [x] Direct port and HTTP consumers observe consistent outcomes.
- [x] Every correction has a dedicated classification/audit test.
- [x] Delegation, last-Owner, protected configuration, cross-Property isolation, and invalidation tests pass.

### C5 — Audit reads and final enforcement

- [x] Migrate Audit query outcomes, session authorization, invalid-cursor handling, DTOs, and Web responses.
- [x] Preserve internal stored detail, historical search, masking, cursor format/protection, and current-reader access checks.
- [x] Replace legacy authorization/validation paths with typed outcome-producing behaviors once all relevant handlers are migrated.
- [x] Remove the compatibility behavior, temporary pagination adapters, obsolete expected-failure exception consumers, and the old Result conversion helper after its remaining test/setup callers migrate.
- [x] Keep centralized unexpected-error handling and framework authentication/authorization handling.
- [x] Update contributor guidance with one complete use-case example, the failure/audit matrix, and transport mapping rules.
- [x] Add focused architecture/contract checks preventing transport leakage and regression to obsolete outcome conventions.

**Acceptance**

- [x] Audit scope, masking, cursor, metadata, and HTTP/schema tests pass.
- [x] No business endpoint serializes Application payloads, stored documents, or Result wrappers directly.
- [x] Expected application failures use the shared outcome convention; no compatibility path remains.

## 6. Verification checklist

| Boundary | Required scenarios |
| --- | --- |
| Domain unit | Valid/rejected transitions, unchanged state on rejection, invariant guards |
| Application unit | Result invariants/defensive copies, typed pipeline failures, authorization before validation, no commit on failed Result, precise denial reasons, single audit owner, cancellation, retries, observability |
| Infrastructure unit | Identity translation, precise database classification, unknown errors propagate, mapping configuration |
| Web functional | Problem Details content type/status/code/fields, safe unexpected errors, result mapping, correlation, existing authentication behavior |
| Application functional with PostgreSQL | Existing success contracts, OpenAPI aliases, corrected classifications, duplicate races, concurrency, Owner/delegation safeguards, rollback after intermediate saves, audit atomicity, invalidation, scoped pagination, Audit masking/cursors |
| Infrastructure integration with PostgreSQL | Real adapter/constraint behavior and query projection/seek translation required by the affected mappings |

- [x] Extend existing focused suites where practical; do not replace real PostgreSQL evidence with mocked EF behavior.
- [x] Capture baseline and post-change HTTP/OpenAPI contracts using the existing in-process or PostgreSQL fixture appropriate to the route.
- [x] Verify denied-audit write failure and success-audit failure both leave business data rolled back.
- [x] Verify failure after an intermediate save cannot leave a succeeded audit or business mutation committed.
- [x] Verify no duplicate denial is produced by pipeline plus handler/coordinator.
- [x] Verify malformed input and read-query rejections do not acquire denied-audit writes.
- [x] Verify secrets, credential values, provider messages, and raw payloads never enter errors or telemetry.
- [x] Record actual test names, commands, counts, failures, and infrastructure limitations; historical counts are not acceptance evidence.

Build Release once after code changes, then run suites sequentially to avoid intermediate-output contention:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
```

Restore dependencies first if required. Unit and Web functional gates must retain their documented infrastructure-free boundary. PostgreSQL suites require healthy Docker/Aspire and actual test-body execution. Environment-blocked evidence leaves the affected acceptance checkbox open.

## 7. Progress and evidence ledger

| Checkpoint | Status | Evidence / unresolved items |
| --- | --- | --- |
| C0 | Complete — 2026-10-17 | [Baseline and compatibility record](../../evidence/result-handling/result-handling-c0-baseline.md): 46 operations, 52 schemas; clean Release build and 321 passing non-PostgreSQL tests; both PostgreSQL suites blocked during setup |
| C1 | Complete — 2026-10-17 | [Foundation evidence](../../evidence/result-handling/result-handling-c1-evidence.md): zero-warning Release build, 355 passing tests, exact C0 OpenAPI parity; PostgreSQL not rerun because Docker is unavailable |
| C2 | Complete — 2026-10-17 | [Property hierarchy evidence](../../evidence/result-handling/result-handling-c2-evidence.md): zero-warning Release build; 545 passing tests (170 PostgreSQL); exact C0 OpenAPI parity |
| C3 | Complete — 2026-10-19 | [Users and Identity evidence](../../evidence/result-handling/result-handling-c3-evidence.md): zero-warning Release build; 564 passing tests (172 PostgreSQL); exact C0 OpenAPI parity |
| C4 | Complete — 2026-10-19 | [Access evidence](../../evidence/result-handling/result-handling-c4-evidence.md): zero-warning Release build; 635 passing tests (222 PostgreSQL); exact C0 OpenAPI parity |
| C5 | Complete — 2026-10-19 | [Audit/final evidence](../../evidence/result-handling/result-handling-c5-evidence.md): zero-warning Release build; 639 passing tests (223 PostgreSQL); exact C0 OpenAPI parity; typed pipeline and architecture enforcement |
| Consolidated verification | Complete — 2026-10-19 | [C5 evidence](../../evidence/result-handling/result-handling-c5-evidence.md): all six suites pass; two explicit scale benchmarks outside this run; no deployment/performance claim |

C0 historical artifacts: [compatibility record](../../evidence/result-handling/result-handling-c0-baseline.md) and [captured OpenAPI](../../evidence/result-handling/contracts/result-handling-c0-openapi.json). Current schema: `/openapi/v1.json`.

C1 artifacts: [contributor guidance](../../architecture/result-handling.md) and [foundation evidence](../../evidence/result-handling/result-handling-c1-evidence.md). C1 adds shared machinery without migrating business handlers or transaction owners.

C2 artifacts: [module evidence](../../evidence/result-handling/result-handling-c2-evidence.md) and updated [contributor guidance](../../architecture/result-handling.md).
C2 completes Properties/Buildings/Floors adoption and database acceptance. Its historical evidence records the temporary boundaries that were closed by C3–C5.

C3 artifacts: [Users/Identity evidence](../../evidence/result-handling/result-handling-c3-evidence.md) and updated [contributor guidance](../../architecture/result-handling.md).
C3 completed account/Identity adoption and database acceptance; its temporary Access adapters were removed in C4.

C4 artifacts: [Access evidence](../../evidence/result-handling/result-handling-c4-evidence.md) and updated [contributor guidance](../../architecture/result-handling.md).
C4 completes Access port/transport migration, explicit classification/audit corrections, and PostgreSQL acceptance.
C4's localized read bridges were removed with C5.

C5 artifacts: [Audit/final evidence](../../evidence/result-handling/result-handling-c5-evidence.md) and the consolidated [contributor guide](../../architecture/result-handling.md).
C5 completes Audit outcomes/DTOs/transport, typed pipeline enforcement, compatibility removal, and all required acceptance.

Record dated evidence here for later maintenance. Keep intentional deferred work separate from completed acceptance; do not close a checkpoint merely because its code was written.

## 8. Completion gate

- [x] All C0–C5 acceptance checkboxes are complete with evidence.
- [x] Release build finishes with zero warnings and zero errors.
- [x] Required unit, HTTP, functional, and PostgreSQL integration checks pass.
- [x] HTTP/OpenAPI differences are limited to the explicit classification corrections and necessary documentation of those corrections.
- [x] Additive audit reason codes are documented; existing audit payloads and records remain compatible.
- [x] Compatibility paths and temporary adapters are removed.
- [x] Contributor documentation explains the standard and shows a complete implementation example.
- [x] Final diff is reviewed for unrelated edits, secrets, generated artifacts, accidental model changes, and contract drift.
- [x] Final report lists completed checkpoints, changed behavior, commands/results, and any remaining evidence limits.

No database migration or performance improvement is claimed by this plan. A newly discovered model-change requirement must be documented separately and follow the reviewed migration process.
