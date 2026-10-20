# Audit read API implementation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Shared core follow-up (2026-10-14): [implementation and regression evidence](../../architecture/audit-core-implementation.md)
> covers synchronized contracts, typed producers, and write validation. Read SQL/indexes are unchanged;
> the large-volume measurements below were not rerun for this follow-up.

> Follow-up (2026-10-13): [visibility policy verification](audit-visibility-evidence.md#verification)
> records the stricter module-owned policies and new detail flag. Counts and benchmarks below
> describe the original 2026-10-12 implementation, not a rerun of large-volume measurements.

Execution date: 2026-10-12. Scope: backend implementation of [AUD-R1–R6](../../archive/plans/audit-read-api-implementation-plan.md), with the [HTTP and deployment contract](../../integration/audit/audit-read-api-contract.md). No production database or frontend was changed.

## Functional verification

| Gate | Result |
| --- | --- |
| Release solution build | Passed, zero warnings/errors |
| Domain unit tests | 28 passed |
| Application unit tests | 74 passed |
| Infrastructure unit tests | 21 passed |
| Web functional tests | 27 passed |
| Application functional tests, real PostgreSQL | 110 passed |
| Infrastructure integration tests, real PostgreSQL | 13 passed; explicit benchmarks excluded from this gate |
| EF pending-model check | No pending changes |
| Forward deployment SQL | Nine concurrent CREATE INDEX operations, five concurrent DROP INDEX operations; no transaction wrapper |

Commands run from the repository root, sequentially by test project:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build
dotnet ef migrations script UserAccountProfile AuditDeniedReadIndexes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build --output artifacts/migrations/audit-read-indexes.sql
```

EF design-time commands used process-local connection configuration as required by the existing factory. The SQL artifact was generated without connecting to a production database. Runtime OpenAPI at `/openapi/v1.json` was verified through the authenticated HTTP functional fixture for all four GET routes and their 200 response schemas.

## Requirement-to-test mapping

| Requirement / behavior | Evidence |
| --- | --- |
| REQ-AUDIT-001/002/003: sensitive writes, actor snapshot, reason/changes/workflow | Existing write-path regressions; detail preserves classified snapshots; workflow/resource filters; read HTTP test proves no new audit rows |
| REQ-AUDIT-004: immutability | Read-only routes and existing append-only guard; populated migration rollback/reapply preserves events |
| REQ-AUDIT-005: original/reversal/refund/superseded links | Existing stored IDs/references are preserved; future financial producers are outside this slice and no new links are fabricated |
| REQ-AUDIT-006 and WF-AUDIT-002: authorized queries | Normalization/validation; PostgreSQL list/detail, actor, workflow, resource and cursor tests; Owner/Manager/granted Cashier scope |
| REQ-AUDIT-007: scope and sensitive values | Inaccessible detail/Property denial; unknown-field and reason masking tests; global events excluded from staff |
| REQ-AUDIT-008: denied commands without secrets | Existing denial/rollback/payload safety regressions; exact denial/reason queries and performance plans |
| REQ-AUDIT-009: no invented retention/SLA | Explicit older ranges remain available; performance results are observations and no retention change exists |
| DEC-074, REQ-PERM-005/012 | Current capability-aware scope; grant/revoke/inactive-account and stale-cursor tests; existing role-mapping invalidation regression tests |
| MG-07 bounded reads | Real SQL capture verifies seek, LIMIT, scope, no list JSON/COUNT/OFFSET; protected reader/filter/purpose cursors |
| Index deployment | Empty/latest migration, populated upgrade, partial creation recovery, repeat apply, rollback/reapply, preserved event and append-only trigger |

Test locations: `tests/Application.UnitTests/Audit`, `tests/Infrastructure.UnitTests/Auditing`, `tests/Web.FunctionalTests/AuditRouteTests.cs`, `tests/Application.FunctionalTests/Infrastructure/AuditReadTests.cs`, and `tests/Infrastructure.IntegrationTests/Data/AuditReadAdapterTests.cs`. Existing regression suites retain transaction, denied-event, scope invalidation and append-only guarantees. Migration persistence checks recreate the EF context; a production host/database restart was not performed.

## Reproducible performance harness

```powershell
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build --filter FullyQualifiedName~AuditReadBenchmark --logger 'console;verbosity=normal'
```

The two explicit test cases create and finally drop their own databases on the test Aspire PostgreSQL container. Synthetic data is seeded with `generate_series`, in 100k batches, without a production endpoint. Bulk seed timing is separate from indexed writes. Records span roughly 365 days, with 100 Properties, a 70% hot Property, 1% null-Property events, 2,000 actors including inactive accounts, tied timestamps, resource/workflow references, JSON payloads, and approximately 0.1% denials.

Each pattern measures 1/10/25 readers, respectively 10/100/250 timed adapter operations, with an independent writer targeting one insert per 100ms plus its execution time. Results include p50/p95/p99, actual writes, table/index bytes and `EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON)` for the actual parameterized adapter SQL. Queries cover recent/older/deep global pages, single/multi-Property scope, actor, Property+actor/action, denial/reason, global denial, resource, workflow, actors and detail.

Environment: Windows host, 12 logical processors, 16,993,005,568 bytes physical RAM; Docker reports 8,231,976,960 bytes available memory. PostgreSQL 17.6, Debian container. Shared buffers 128 MiB, work memory 4 MiB, effective cache size 4 GiB, max connections 100. Physical storage latency and OS/storage cache state are uncontrolled.

PostgreSQL-buffer-cold measurements explicitly evict this disposable database's audit/user relation and index buffers using `pg_buffercache`, recording evicted and remaining buffers before each of three samples. They do not flush other databases or the host OS. Concurrent series reuse warmed paths but the complete dataset cannot fit in shared buffers. Adapter latency includes EF/Npgsql work, not HTTP/authentication/masking overhead. Writes are synthetic single-row inserts, not complete business mutation workflows. These observations are not a business SLA.

Ignored raw artifacts are written to `artifacts/audit-benchmark/{recordCount}/measurements.json` and `plans.json`. The seven-index 1M baseline is retained under `artifacts/audit-benchmark/baseline-seven-indexes/1000000/`.

## Measured adjustment and execution limits

The initial seven-index 1M run passed. At 25 readers, most event/detail patterns had p95 between 6.73 and 74.66ms; actor lookup was 93.02ms. Sparse Property denials were 158.84ms. Their plan scanned 48,300 candidate rows, removed 48,251 by filter, touched 7,348 buffer blocks, and took 29.169ms database execution time. This measured scan justified two small partial indexes for `Outcome = 'Denied'`, global and Property-prefixed, in the forward `AuditDeniedReadIndexes` migration. No general index was added for every filter combination.

The initial 10M run seeded all records but lost its database transport during the index phase after roughly 13 minutes. It produced no completed 10M measurement artifact and is not capacity evidence. Final optimized 1M and 10M runs subsequently passed; results are recorded below.

## Optimized 1M results

Times are milliseconds, 25 concurrent readers, 250 samples per pattern. Cold observations are three serial reads after verified PostgreSQL buffer eviction; initial samples can also include EF/JIT initialization.

| Pattern | p50 | p95 | p99 | Buffer-cold min–max |
| --- | --- | --- | --- | --- |
| global-recent | 7.32 | 77.85 | 110.11 | 2.22–61.99 |
| global-older | 9.45 | 20.19 | 24.11 | 2.2–2.41 |
| global-deep | 6.59 | 13.92 | 23.36 | 2.39–38.68 |
| property-recent | 7.39 | 13 | 14.11 | 2.36–80.5 |
| multi-property | 8.6 | 15.23 | 18.1 | 2.41–2.47 |
| actor | 5.47 | 11.8 | 13.87 | 2.27–10.06 |
| property-actor | 5.2 | 10.05 | 13.16 | 2.29–6.25 |
| property-action | 7.9 | 16.62 | 24.42 | 2.36–5.77 |
| denied-reason | 7.64 | 18.07 | 19.23 | 2.42–5.8 |
| global-denied | 6.72 | 11.58 | 13.4 | 2.49–5.2 |
| resource | 4.75 | 9.63 | 12.84 | 1.77–4.97 |
| workflow | 4.44 | 8.41 | 9.14 | 1.71–5.28 |
| actors | 64.13 | 114.14 | 139.63 | 12.79–36.78 |
| detail | 4.47 | 7.03 | 8.73 | 1.46–77.91 |

Seed: 13.21s; concurrent index migrations: 12.17s. Table: 819,429,376 bytes; indexes: 447,799,296 bytes. All 42 cold probes reported zero remaining target buffers before the read.

Sparse denial plan: 49 returned rows, 21 filtered rows, 72 shared-hit blocks, 0.152ms execution; PostgreSQL chose the global denied partial index for this hot Property. Global denial: 51 rows, 53 blocks, 0.140ms execution. Exact plans are retained in the ignored raw artifact.

Synthetic writes: baseline p50/p95/p99 27.49/30.42/30.80ms (20 writes); concurrent 94.31/593.03/593.03ms (14 writes). The small concurrent write sample and flush/cache differences prevent a reliable write-capacity claim. Read indexes add storage and write maintenance; production throughput needs workload-specific validation.

## Optimized 10M results

Both explicit benchmark cases passed on the final nine-index schema. Times below are milliseconds at 25 readers, 250 samples per pattern. Returned adapter rows include the extra lookahead row; the HTTP handler removes it.

| Pattern | p50 | p95 | p99 | Buffer-cold min–max |
| --- | --- | --- | --- | --- |
| global-recent | 6.39 | 97.74 | 128.46 | 4.76–35.12 |
| global-older | 6.37 | 11.45 | 12.84 | 4.24–8.62 |
| global-deep | 7.98 | 13.47 | 15.52 | 7.91–18.19 |
| property-recent | 6.32 | 10.14 | 12.16 | 7.53–20.32 |
| multi-property | 5.45 | 10.48 | 12.42 | 6.62–10.05 |
| actor | 4.16 | 11.93 | 13.68 | 13.64–25.69 |
| property-actor | 6.33 | 11.99 | 13.19 | 33.05–55.73 |
| property-action | 6.16 | 13.42 | 23.82 | 15.88–21.08 |
| denied-reason | 5.85 | 10.33 | 12.87 | 38.03–56.29 |
| global-denied | 5.02 | 9.36 | 10.94 | 19.21–22.68 |
| resource | 4.09 | 6.83 | 9.2 | 4.42–5.51 |
| workflow | 3.46 | 6.63 | 8.55 | 5.03–7.39 |
| actors | 60.11 | 99.39 | 111.06 | 460.47–963.63 |
| detail | 4.84 | 158.3 | 162.77 | 4.26–10.04 |

Seed: 331.81s; concurrent index migrations: 442.39s (approximately 7.4 minutes). Table: 8,194,146,304 bytes; indexes: 4,493,819,904 bytes. Allow additional transient build/WAL headroom and overlapping old indexes in a populated production upgrade; these final sizes are not peak deployment disk demand. All 42 cold probes reported zero remaining target buffers.

Deep continuation plan: 0.075ms execution and 47 shared-hit blocks. Denial/reason: 0.357ms and 150 blocks. Resource: 0.045ms and five blocks. Workflow: 0.048ms and four blocks. Actor lookup: 11.329ms and 9,147 blocks; SQL uses the scoped indexed EXISTS path, with a bounded user-directory sort rather than application-level per-event lookups.

Synthetic writes: baseline p50/p95/p99 4.41/7.55/19.63ms (20 writes); concurrent 7.75/66.58/84.15ms (35 writes). These small samples show local tail effects, not sustainable production write throughput.

Remaining limits: global recent reads and actor discovery have roughly 98–99ms p95 in this run; detail reaches 158.30ms p95 despite a fast point-lookup plan. Flush scheduling, connection/runtime and uncontrolled storage/cache effects can affect end-to-end adapter tails. No production HTTP SLA or uniform performance for arbitrary combinations is claimed. Rebenchmark actual tenant/actor cardinality and write workload before infrastructure sizing; especially actor discovery with a much larger user directory and rare exact filters over unrestricted history.

AUD-R1–R6 implementation gates are complete. Production migration execution, persistent shared protected Data Protection key storage, production-load acceptance and downstream frontend integration remain deployment/integration responsibilities and were not performed here.
