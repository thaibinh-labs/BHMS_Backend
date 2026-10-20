# C2 — Properties, Buildings, and Floors evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

- **Date:** 2026-10-17
- **Scope:** C2 of the [result refactor checklist](../../archive/plans/result-handling-refactor-plan.md).
- **Authority:** Existing requirements, DEC-074, [C0 contracts](result-handling-c0-baseline.md),
  and the approved C2 transaction/lifecycle boundaries. No new endpoint, permission, schema field,
  database model, migration, or retry policy was introduced.

## Implementation

| Boundary | Implemented change |
| --- | --- |
| Domain | `Property`, `Building`, and `Floor` lifecycle methods return `LifecycleTransitionOutcome`; invalid transitions preserve state |
| Application | All 15 Property/hierarchy handlers and their requests return `Result<T>`; payloads use `PropertyDto`, `PropertySummaryDto`, `PropertyStatusDto`, `BuildingDto`, and `FloorDto` |
| Transactions | Nine mutation owners inspect rejections before save/commit; module cleanup rolls back, disposes, and clears tracking before independent denial writes |
| Errors | Explicit module factories replace ordinary semantic throws; broad lifecycle `InvalidOperationException` translation is removed |
| Pagination | `PagedQuery<T>` and both helper overloads return `Result<PagedResult<T>>`; invalid execution-time snapshots fail before database execution |
| Web | Separate Property/Building/Floor response records and `PageResponse<T>`; existing AutoMapper registration discovers the Web response profile |
| Compatibility | Eight explicit response/page aliases preserve historical OpenAPI identifiers; endpoint success metadata remains explicit |
| Later consumers | Temporary Property Access-read and legacy Access-pagination adapters preserve C4 port behavior |

Capability/resource scope, relationship predicates, parent/descendant guards, canonical statuses,
validation keys, independent denied-write ownership, and safe current-version disclosure remain
in their existing boundaries. Recognized unique constraints and serialization/concurrency failures
retain their per-operation mappings. Property creation still maps its named uniqueness constraint;
it acquires no new serialization retry/mapping policy.

Guard rejections retain the existing minimized denial. Duplicate and concurrency rejections
continue without a denial. A denied-write fault propagates even when the database classifier would
otherwise recognize it. Unexpected programming/provider failures, audit failures, and cancellation
remain exceptional. Success audit factories and persisted audit representations are unchanged.

One concurrency gap is closed as required by C2's stale/no-op acceptance: Property detail updates
now compare the supplied revision before mutation, so a stale request containing unchanged fields
returns `409 concurrency_conflict` instead of bypassing EF's update check. It writes no audit or
business change. Current-version metadata remains scoped before disclosure.

## Contract evidence

The C0 snapshot remains unchanged. The C2 capture contains **35 paths, 46 operations, and 52 schemas**,
and is byte-for-byte identical to C0:

```text
SHA256 7A2D37086D617C0AE03937242784661F11CA363F6C08FD422AC8560545DCBAFB
```

Capture command:

```powershell
./scripts/capture-result-contract-baseline.ps1 -OutputPath artifacts/contract-baselines/c2-openapi.json
```

`PropertyResponseContractTests` independently selects the same business routes and reachable
schemas and compares them with the historical snapshot. It also verifies response mappings for
null optional fields, maximum revisions, parent identifiers, and all three page types.
Existing PostgreSQL HTTP tests now deserialize the migrated endpoints into Web-owned responses.
Statuses, Locations, route/query spelling, field types/nullability, operation identifiers,
descriptions, and schema aliases remain covered.

Clarification to the baseline's field-casing shorthand: Create Property already uses camel-case
`code`/`name`/`address`/`description` validator overrides. Other validators retain their existing
keys, including MediatR `Page`/`PageSize` and Access `page`/`pageSize`. C2 changes no validator casing.

## Verification

Docker Desktop was initially stopped. Starting the installed engine restored real PostgreSQL
execution (Docker server 29.6.2). Before building C2, the existing C1 binaries passed **147**
Application functional and **13** Infrastructure integration tests, establishing a database baseline.

The final Release build completed with **zero warnings and zero errors**:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
```

Each suite used the following command with its project and TRX filename:

```powershell
dotnet test tests/<project> -c Release --no-build --no-restore `
  --logger 'trx;LogFileName=<suite>.trx' `
  --results-directory artifacts/test-results/result-handling-c2
```

| Project | Passed | Verification boundary |
| --- | ---: | --- |
| Domain.UnitTests | 28 | Domain invariants and explicit lifecycle outcomes |
| Application.UnitTests | 258 | Result/pipeline contracts, pagination validation, nine mutation guard paths and audit-fault propagation |
| Infrastructure.UnitTests | 37 | Infrastructure logic without external I/O |
| Web.FunctionalTests | 52 | In-process HTTP/Problem Details, mapping registration, and C0 OpenAPI parity |
| Application.FunctionalTests | 157 | Real PostgreSQL HTTP/DI, scope isolation, lifecycle, rollback, duplicate races, hierarchy races, pagination, and provider projections |
| Infrastructure.IntegrationTests | 13 | Real PostgreSQL adapter, constraints/migrations, persistence, and audit behavior |
| **Total** | **545** | **375 infrastructure-free + 170 PostgreSQL tests** |

New focused evidence:

- `PropertyMutationOutcomeTests`: all nine capability guard paths stop before SaveChanges/commit,
  clean up before exactly one independent denial, forward cancellation, and propagate independent
  audit faults and unexpected `InvalidOperationException`.
- `PropertyResultTransactionTests`: each resource rolls back a typed concurrency result injected
  after a real PostgreSQL save; both business updates and success audits disappear. Duplicate
  results discard pending entities/audits; lifecycle rejections persist exactly one independent
  denial. The context has no transaction or tracked entries and a subsequent save writes nothing.
- Existing hierarchy concurrency tests consume returned failure kinds directly and still prove
  one valid winner with no inactive-parent/active-descendant inconsistency.
- Existing duplicate-race, intermediate-save exceptional rollback, scoped/filtered pagination,
  empty/overflow pages, and AutoMapper/Npgsql projection tests pass.

Local logs, TRX files, and the regenerated snapshot are under ignored `artifacts/`.
`git diff --check` passes. The final diff contains no migration/model-snapshot or generated artifact.

## Remaining boundaries

C3–C5 are pending. Users, Access, and Audit contracts, their transaction coordinators, and the
pipeline compatibility bridge retain their checkpoint boundaries. Remove both temporary adapters
in C4. No live deployment, frontend acceptance, or performance improvement is claimed. The two
explicit million/ten-million audit benchmarks were not selected; their discovery messages are
separate from the 13 passing ordinary integration tests. Existing staged C0/C1 changes were
preserved; this checkpoint was neither staged nor committed.
