# Audit read APIs — implementation checklist

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Completed for the recorded scope. Use current guidance from the [documentation index](../../README.md); deferred checks remain deferred. Historical execution records below were not rerun.

> Follow-up (2026-10-13): [modular visibility implementation](../../architecture/audit-visibility-policy.md) refines
> AUD-R1 field classification and adds actor-access redaction metadata. The original query,
> migration and large-volume evidence below remains historical evidence for those boundaries.

- **Created:** 2026-10-12
- **Status:** Complete for this backend slice; functional, migration, and opt-in 1M/10M PostgreSQL performance gates passed. See [execution evidence](../../evidence/audit/audit-read-api-evidence.md) and [HTTP contract](../../integration/audit/audit-read-api-contract.md).
- **Target:** Up to 10 million audit events in the existing PostgreSQL database.

## 1. Outcome, authority, and agreed decisions

Deliver secure audit-history reads for a central viewer and contextual resource/workflow history. Preserve the existing audit write path, append-only guarantees, and DEC-074 authorization model.

Business authority:

- [MG-06: User, Permission and Audit](../../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md): `REQ-AUDIT-001`–`009`, `REQ-PERM-005/012`, `BR-PERM-003/007/010`, and `WF-AUDIT-002`.
- [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration): current contextual role/grant authority.
- [MG-07 NFR](../../../../BHMS_Specifications/02-reports/dashboard-reports-nfr-specification.md): bounded pagination, scoped reads, and no invented numeric latency SLA.
- Repository contracts: [audit foundation](../../architecture/audit-core-implementation.md), [authorization](../../integration/access/property-authorization.md), [API errors](../../integration/api-error-contract.md), [coding standard](../../development/coding-standard.md), [testing](../../development/testing-strategy.md), and [migrations](../../operations/database-migrations.md).

| Decision | Implementation default |
| --- | --- |
| Storage | Existing PostgreSQL `AuditEvents`; no separate search service initially |
| Navigation | Cursor pagination; no numbered pages or exact total count |
| Central viewer | Last seven days by default; older explicit ranges remain available |
| Exact resource/workflow | Full history available without a date range |
| Event page size | Default 50; maximum 100 |
| Ordering | `OccurredAtUtc DESC, Id DESC` |
| Visibility | Current effective `audit.read` at each Property; global events Owner-only |
| Payload | Compact summaries; permission-filtered detail loaded on demand |
| Outcomes | Preserve current `Succeeded` and `Denied` |
| Initial coverage | Existing User/access/Property/Building/Floor events only |

The user selected the scale, central plus resource history, cursor navigation, and recent-default/full-history behavior. Endpoint shapes, indexes, and DTOs below are now implemented backend contracts, documented in the linked HTTP contract and runtime OpenAPI.

Excluded from this release: audit mutation APIs, retention/deletion, export, exact counts, arbitrary JSON/free-text audit search, partitioning, replicas, separate search infrastructure, and new business modules. Frontend implementation belongs to a separate integration task after OpenAPI publication.

## 2. Baseline implementation and important limits

- The original `AuditService` staged successful events in the business transaction and wrote denied events through an independent audit context. The [2026-10-14 shared audit core](../../architecture/audit-core-implementation.md) retains these paths through `ApplicationAuditService` and `AuditEventWriter` while centralizing contracts and validation.
- Infrastructure owns `AuditEvent`; it is not exposed by `IApplicationDbContext` in Application. Retain that boundary.
- Before this slice, indexes covered time, actor/time, resource/time, workflow, and Property/time but omitted complete cursor ordering. Forward migrations now provide the ordering keys and measured denial paths.
- `IAccessService.GetPropertyScopeAsync(userId, Capabilities.AuditRead, ...)` already resolves capability-aware scope. The ordinary Property scope resolver is not sufficient for audit reads.
- Global account/shared-role/cross-Property access events can have `PropertyId = null`. Staff cannot receive these events merely because their Property appears inside the changes payload.
- Historical resource references and workflow references are optional. Missing values must remain missing; do not fabricate or rewrite immutable events.
- Actor names are not stored as historical display-name snapshots. Any directory name enrichment must be identified as current, and missing actors must still display by stored identity.
- The specification discusses denied/failed actions, while the implemented audit contract has only two outcomes. This read slice preserves the implemented failure classification; it does not relabel infrastructure failures or add a persisted `Failed` outcome.

## 3. Delivery checkpoints

Execute in order: **AUD-R1 → AUD-R2 → AUD-R3 → AUD-R4 → AUD-R5 → AUD-R6**. Add focused tests with each checkpoint; AUD-R6 consolidates acceptance evidence.

| Checkpoint | Deliverable | Depends on | Status |
| --- | --- | --- | --- |
| AUD-R1 | Application contracts and visibility policy | Current source/spec review | Verified |
| AUD-R2 | Scoped cursor list and event detail | AUD-R1 | Verified |
| AUD-R3 | Filter metadata and actor lookup | AUD-R2 | Verified |
| AUD-R4 | Index migration and deployment procedure | AUD-R2/R3 query shapes | Verified |
| AUD-R5 | Large-volume PostgreSQL benchmark | AUD-R4 | Verified: 1M and 10M passed |
| AUD-R6 | Regression evidence, OpenAPI, and client handoff | AUD-R1–R5 | Verified |

### AUD-R1 — Lock contracts and visibility policy

- [x] Recheck the working tree, current audit producers, action codes, and approved specifications before implementation; preserve unrelated changes.
- [x] Add an Application `Audit` module for queries, validators, DTOs, and a narrow `IAuditReadStore` port. Implement the port in Infrastructure using the existing EF context; do not add a generic repository or expose the persistence entity.
- [x] Define list/detail/actor/filter-option DTOs and document them in this plan or a linked contract document before wiring endpoints.
- [x] Inventory action codes from all current producers, including literal access codes such as `access.user.replace` and `access.property.replace`; do not rely only on `AuditAction` constants.
- [x] Define an Application-owned field visibility policy keyed by action/resource/field. Audit read permission does not independently grant sensitive domain visibility.
- [x] Allow known safe metadata, identifiers, codes, and statuses. Gate sensitive values by current Property/domain permissions. Redact unknown fields by default, including for Owner, until their classification is explicit.
- [x] Classify free-text business reasons, resource references, historical role/capability snapshots, and before/after values; do not return raw stored JSON as the HTTP contract.
- [x] Record requirement-to-test mappings for scope, masking, immutable history, workflow lookup, and permission invalidation.

**Exit evidence:** Explicit DTOs and visibility rules cover every existing event producer; future/unknown fields have a safe fallback.

### AUD-R2 — Scoped event list, detail, and cursor

#### Proposed HTTP surface

| Method and route | Behavior |
| --- | --- |
| `GET /api/v1/audit-events` | Central, resource, and workflow lists using one scoped query implementation |
| `GET /api/v1/audit-events/{eventId:guid}` | Event detail after scope and field-visibility checks |

List query parameters:

| Parameters | Rules |
| --- | --- |
| `propertyId`, `actorId` | Exact nonempty UUID filters; never authorization proofs |
| `actorKind` | `User` or `System`; a System filter cannot also supply an actor ID |
| `action`, `resourceType`, `reasonCode`, `workflowReference` | Exact codes/references; bounded by existing column lengths |
| `resourceId` | Exact nonempty UUID; requires `resourceType` |
| `outcome` | `Succeeded` or `Denied` |
| `fromUtc`, `toUtc` | Both supplied or both omitted; UTC/offset input normalized to UTC; `fromUtc < toUtc` |
| `limit` | Integer 1–100; default 50 |
| `cursor` | Opaque authenticated continuation token |

All supplied filters combine with AND. An unknown but well-formed action/resource/reason code returns an empty result rather than preventing investigation of historical codes absent from current metadata.

- [x] Resolve authoritative audit scope on every request. Active protected Owner access includes null-Property events; staff scope contains only Properties with effective `audit.read`.
- [x] Apply the scope predicate inside SQL before filters and pagination, including detail and workflow queries. Never retrieve an unscoped page and filter it in memory.
- [x] Return `403 forbidden` when the actor has no audit access. Return `404 resource_not_found` for an explicitly inaccessible Property and for both missing/inaccessible event details.
- [x] Default a first central-list request without dates to `[now - 7 days, now)`. An exact resource pair or workflow reference without dates uses full history up to the first request's server time.
- [x] Use half-open date ranges `[fromUtc, toUtc)` and freeze the effective upper boundary for continuation. Return effective boundaries; `effectiveFromUtc` is null for full history.
- [x] Return `{ items, hasMore, nextCursor, effectiveFromUtc, effectiveToUtc }`; `nextCursor` is null on the final page. Do not execute `CountAsync` or return page numbers/totals.
- [x] Project only summary scalar fields: event ID/time, actor kind/ID, action, resource type/ID, authorized safe resource reference, Property ID, outcome/reason code, and workflow reference. Exclude JSON payloads and business-reason text from list queries.
- [x] Use no-tracking reads, `limit + 1`, and SQL ordering/seek on `(OccurredAtUtc, Id)`. Preserve database timestamp precision and PostgreSQL UUID ordering; do not sort/compare the cursor in .NET.
- [x] Implement detail using a scoped event lookup, followed by current Property permission checks and explicit DTO projection/masking. Avoid source-entity joins that hide historical audit rows after resources change.
- [x] Implement an Application-facing cursor codec with an Infrastructure authenticated-protection adapter. Keep ASP.NET/provider-specific types outside Application; document persistent protected key storage as a production deployment prerequisite (not validated on a production host here).
- [x] Bind cursor version, reader ID, access version, canonical filters, limit, effective dates, and last database ordering pair. Cursor content is never an authorization grant.
- [x] When a continuation omits filters, reuse the protected normalized filters; when it supplies filters, require a match. Do not recalculate seven-day defaults on continuation.
- [x] Map malformed, tampered, mismatched, or stale cursors to `400 validation_failed` with a `cursor` field error requiring restart. Existing stale bearer authentication may return `401` before cursor processing.
- [x] Pass cancellation tokens throughout. Audit responses use `Cache-Control: private, no-store`; do not log raw cursor, filter/request payloads, or detail values.
- [x] Keep reads side-effect-free: do not implement `IAuditedRequest` for ordinary audit queries or add a new audit-read action/write policy.

SQL shape for descending continuation:

```sql
-- Scope and business filters are applied to this query before LIMIT.
WHERE ("OccurredAtUtc", "Id") < (@lastOccurredAtUtc, @lastId)
ORDER BY "OccurredAtUtc" DESC, "Id" DESC
LIMIT @limitPlusOne
```

**Exit evidence:** Real PostgreSQL tests prove scoped list/detail, unique ordering, correct continuation, and bounded scalar-only list queries.

**Consistency limit:** The fixed upper timestamp is not an MVCC snapshot across requests. A transaction staged earlier but committed later may appear only after refresh. Do not claim commit-order completeness or hold a database transaction across browser requests.

### AUD-R3 — Filter metadata and actor lookup

| Method and route | Behavior |
| --- | --- |
| `GET /api/v1/audit-events/filter-options` | Static current action/resource/outcome metadata; no audit-table aggregate |
| `GET /api/v1/audit-events/actors` | Scoped searchable User actor choices, including inactive accounts |

- [x] Require current audit access for both endpoints; metadata must not include live counts or a global User/Property directory.
- [x] Return current code/label metadata from the producer inventory. Preserve raw codes in history when a historical code lacks a current label.
- [x] Actor lookup accepts optional `propertyId`, paired date bounds, `search`, `limit`, and its own cursor. Default to seven days, limit 20, maximum 50; an empty search may return the first bounded page.
- [x] Query Users with a scoped/date-filtered `EXISTS` over events where `ActorId` matches. Include inactive accounts; do not scan/materialize the entire audit table into a distinct actor list.
- [x] Search current display names using the existing safe directory normalization, order by database `DisplayName, Id`, and use an authenticated actor-specific cursor with reader/access/filter binding.
- [x] Return actor ID, current display name, and active status, with `hasMore/nextCursor` and effective dates. Exclude login/contact details, memberships, and unrelated Property information.
- [x] A missing directory actor remains readable by stored ID in event history; actor lookup must not block exact actor filtering. Offer System via static actor-kind metadata.
- [x] Do not reuse an administration-only User endpoint by broadening its permissions. Actor lookup is authorized by audit scope and exposes only audit-relevant actors.

**Exit evidence:** Staff can select actors from authorized history without discovering actors present only outside their scope.

### AUD-R4 — Forward index migration and safe deployment

Use B-tree indexes matching the final predicates and cursor ordering. Both time and ID ordering keys are descending; equality prefixes precede them.

| Access path | Index keys | Partial predicate |
| --- | --- | --- |
| Global time | `OccurredAtUtc DESC, Id DESC` | None |
| Property time | `PropertyId, OccurredAtUtc DESC, Id DESC` | `PropertyId IS NOT NULL` |
| Actor time | `ActorId, OccurredAtUtc DESC, Id DESC` | `ActorId IS NOT NULL` |
| Exact resource | `ResourceType, ResourceId, OccurredAtUtc DESC, Id DESC` | None |
| Workflow | `WorkflowReference, OccurredAtUtc DESC, Id DESC` | `WorkflowReference IS NOT NULL` |
| Property actor | `PropertyId, ActorId, OccurredAtUtc DESC, Id DESC` | Both IDs non-null |
| Property action | `PropertyId, Action, OccurredAtUtc DESC, Id DESC` | `PropertyId IS NOT NULL` |
| Sparse global denial (measured addition) | `OccurredAtUtc DESC, Id DESC` | `Outcome = 'Denied'` |
| Sparse Property denial (measured addition) | `PropertyId, OccurredAtUtc DESC, Id DESC` | `PropertyId IS NOT NULL AND Outcome = 'Denied'` |

- [x] Add a forward EF migration, designer, and model snapshot; never edit an already shared migration.
- [x] Review actual generated SQL and Npgsql query translation against PostgreSQL, including nullable predicates and row comparison.
- [x] Replace superseded indexes only after replacements are valid. Keep the primary key, constraints, and append-only trigger unchanged.
- [x] Keep large JSON columns outside covering indexes. Do not add indexes for every possible filter combination by default.
- [x] Use concurrent creation/removal for populated deployments with explicit transaction suppression where required. Check the EF-generated deployment artifact does not wrap concurrent DDL in a transaction.
- [x] Document partial failure/retry handling, invalid-index detection and recovery, disk headroom, and restoration of prior indexes. A schema migration rollback must never delete audit data.
- [x] Verify empty-database migration, populated upgrade, repeated application, restart persistence, append-only guards, and no pending EF model changes.

**Exit evidence:** Migration artifacts are consistent, PostgreSQL upgrade checks pass, and an operator can recover an interrupted index deployment without rewriting history.

### AUD-R5 — Performance benchmark at realistic volume

- [x] Add an opt-in benchmark harness using a dedicated disposable PostgreSQL database. Never seed benchmark records through a production endpoint or an existing user database.
- [x] Generate 1M and 10M synthetic events with valid constraints, realistic JSON widths, skewed Property/actor/action distributions, equal timestamps, old history, inactive actors, workflow chains, and sparse denied events.
- [x] Benchmark global seven-day and older-range lists; single/multi-Property scope; exact actor/resource/workflow history; Property+actor; Property+action; outcome/reason filters; and actor lookup.
- [x] Compare first-page and deep continuation queries without paying traversal time to construct the measurement position. Benchmark actor lookup separately from event pagination.
- [x] Exercise 1, 10, and 25 concurrent readers alongside representative audit writes. Record machine/database versions, memory/storage, dataset distribution, cache state, and write rate.
- [x] Capture `EXPLAIN (ANALYZE, BUFFERS)`, p50/p95/p99 latency, rows scanned/returned, buffer reads, index/table size, and write overhead. Separate warm-cache and cold-cache observations.
- [x] Confirm no OFFSET, exact COUNT, unbounded materialization, JSON list projection, or per-event directory/permission N+1 queries.
- [x] Investigate broad scans, large sorts, and sparse-filter costs on the large dataset; document evidence-backed index/query adjustments and rerun affected checks.
- [x] Record measured capacity and remaining slow cases in `docs/evidence/audit/audit-read-api-evidence.md`. Do not convert observations into a business SLA or claim all filter combinations are equally fast.

**Exit evidence:** Reproducible measurements cover the selected 10M-record target and explain selective-query/deep-page behavior and write costs. Unresolved performance cases remain explicitly open; functional success alone does not complete this checkpoint.

The 1M baseline justified sparse-denial indexes in a second forward migration. Partitioning, a global action index, or separate read infrastructure require further measured justification. Event count alone is not the trigger. Any partitioning proposal must also review the current UUID primary key, event-detail lookup, append-only protection, and absence of an approved retention policy.

### AUD-R6 — Acceptance, publication, and client handoff

- [x] Complete the test matrix below and run the documented checks. Record exact commands, outcomes, and environment blockers in the evidence document.
- [x] Publish OpenAPI for all four routes, DTOs, filters, limits, errors, authentication, cursor navigation, and nullable historical metadata.
- [x] Document client behavior: central seven-day default, explicit older ranges, filter change resets cursor, remembered cursors for previous pages, cancellation, and detail loaded on demand.
- [x] Document contextual mappings: Property history includes its Property events; Building/Floor/Role/User target history uses an exact resource pair; User activity uses `actorId`.
- [x] Document that a staff User/Role timeline excludes global null-Property events and that workflow results can be a scoped subset. Do not imply complete global history.
- [x] Provide actor lookup and event filter examples without real personal data or credentials. Current metadata labels are not historical identity snapshots.
- [x] Link the released read contract from the audit foundation and relevant implementation docs; retain historical write-path evidence as historical.
- [x] Review the final diff for scope, sensitive data, migration completeness, generated artifacts, and consistency with repository conventions.
- [x] Mark a checkpoint complete only when its exit evidence exists; keep PostgreSQL, performance, and downstream frontend evidence separate.

## 4. Required test matrix

| Boundary | Required scenarios |
| --- | --- |
| Application unit | Date/default normalization; limits; resource pair; exact-code filters; no-access denial; visibility rules and unknown-field redaction |
| Infrastructure unit | Cursor round-trip/protection, token purpose separation, tampering, reader/filter/limit/access mismatch, timestamp precision |
| Web functional | Route binding, authentication, standard Problem Details, response DTO/OpenAPI shape, cache headers; no database claims |
| Application functional + PostgreSQL | Owner global/property events; Manager contextual access; baseline Cashier deny; granted Cashier allow only at B; edited mapping and revoked/inactive access |
| Application functional + PostgreSQL | Missing/out-of-scope detail both 404; explicit out-of-scope Property 404; actor IDs and workflow references cannot bypass scope; null-Property events hidden from staff |
| Application functional + PostgreSQL | Current permission masking of changes/reasons/references; historical snapshots do not authorize readers; no raw secret/profile payload leakage |
| Application functional + PostgreSQL | Equal timestamps, deep cursor pages, no duplicates for an unchanged dataset, concurrent inserts and late commits, empty/final pages, retained historical IDs |
| Application functional + PostgreSQL | Actor lookup includes inactive actors, excludes actors found only outside scope, remains bounded, and requires no management capability |
| Infrastructure integration + PostgreSQL | Actual Npgsql seek translation and UUID ordering; scoped SQL predicates; list projection excludes JSON; migration/upgrade/index/trigger guarantees |
| Existing regression suites | Atomic succeeded audit, isolated denial, audit-write rollback, append-only protection, authorization invalidation, existing API behavior |
| Opt-in performance harness | 1M/10M datasets, all benchmark patterns, concurrent reads/writes, query plans and recorded measurement limits |

Verification commands follow [testing-strategy.md](../../development/testing-strategy.md). Build once, then run test projects sequentially. Executed results and benchmark limits are recorded in the evidence document.

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build
```

PostgreSQL suites require healthy Docker/Aspire. EF design-time commands require the existing process-local connection configuration described in the migration runbook; never introduce fallback credentials. Benchmark execution is separate and its exact harness command must be recorded when implemented.

## 5. Completion checklist

- [x] AUD-R1–AUD-R6 exit evidence is recorded and linked.
- [x] Required MG-06 reads and masks work without cross-Property leakage.
- [x] Global events remain Owner-only; current permission changes take effect on new requests.
- [x] Pagination and actor discovery are bounded and do not require full-history counts or deep offsets.
- [x] Index deployment and interrupted-deployment recovery are verified on PostgreSQL.
- [x] 10M-record performance evidence is reproducible and unresolved limitations are stated.
- [x] OpenAPI and client handoff describe actual released behavior.
- [x] No new audit writes, business modules, retention rules, or unapproved infrastructure were introduced.

## Technical references

- [EF Core pagination](https://learn.microsoft.com/en-us/ef/core/querying/pagination): unique ordering, seek pagination, and matching indexes.
- [Npgsql row-value comparisons](https://www.npgsql.org/efcore/mapping/translations.html#row-value-comparisons): provider-side tuple comparisons.
- [PostgreSQL multicolumn indexes](https://www.postgresql.org/docs/current/indexes-multicolumn.html): leading equality predicates and range access.
- [PostgreSQL concurrent index creation](https://www.postgresql.org/docs/current/sql-createindex.html): transaction restrictions and failed-build recovery.
- [PostgreSQL EXPLAIN](https://www.postgresql.org/docs/current/using-explain.html): plan and buffer evidence.
