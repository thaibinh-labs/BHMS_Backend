# Result refactor C1 — foundation and compatibility evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

- **Date:** 2026-10-17 (Asia/Saigon).
- **Status:** C1 complete; C2–C5 not started.
- **Scope:** Immutable Application outcomes, typed expected errors, a constrained compatibility
  behavior, outcome-aware logging, and the Web Problem Details mapper.
- **Prerequisite:** [C0 baseline](result-handling-c0-baseline.md). Existing planning/C0 working-tree
  changes were preserved; no commit was created.

## 1. Implemented boundaries

- Added `Application/Common/Results`: sealed `Result`/`Result<T>`, immutable `ApplicationError`,
  `ApplicationErrorKind`, and read-only/static-factory interfaces.
- Added `ResultCompatibilityBehaviour` after logging and before existing authorization/validation.
  DI closes it only for compatible outcome responses; existing response types retain the legacy path.
- Returned failures now record `Rejected` in logs/metrics/Activity; successful results remain
  `Succeeded`. Rejected results do not receive Activity success status or leak error metadata.
- Added `ApplicationProblemDetails.ToHttpResult` in Web. It uses existing Problem Details execution,
  taxonomy/correlation defaults, exact field errors, and optional safe concurrency metadata.
- Added [contributor guidance](../../architecture/result-handling.md) and updated API/audit/coding guidance to distinguish
  available C1 foundation from pending module adoption.

No production handler, port signature, Domain transition, transaction runner, database model,
persisted audit reason, authentication behavior, business route, or transport schema was migrated.
The old Result/helper remains for its existing consumers. Module-owned failure factories and the
approved Access classification corrections remain later-checkpoint work.

## 2. Focused acceptance coverage

| Proof | Tests / scenarios |
| --- | --- |
| Outcome invariants | `ResultTests`: success/failure access, null prevention, default struct value, complementary states, immutable field copies, metadata restrictions, explicit audit metadata |
| Known legacy conversion | `ResultCompatibilityBehaviourTests`: all semantic kinds, exact mixed-case/nested validation keys, Identity validation, typed and completion results, existing-result identity, conversion after inner finally cleanup |
| Exceptional failures | Same suite: raw database/concurrency, programming/audit-contract/unknown-conflict exceptions propagate; cancellation retains canceled-task/token semantics |
| Actual DI pipeline | `ResultPipelineTests`: real Application registration and MediatR dispatch, constrained behavior order, legacy response exclusion, authorization before validation, anonymous rejection, handler conversion, one denied write, denied-audit persistence failure propagation |
| Safe observability | `RequestLoggerTests`: typed success/rejection logs and Activity status/tags, no error/version/reason leakage, cancellation versus unexpected failure classification |
| HTTP equivalence | `ResultProblemDetailsTests`: all seven typed error kinds match legacy JSON (except per-request traceId), status/content type/title/type/code/fields/details/currentVersion; traceId present; audit metadata and wrappers absent |
| Existing behavior | Full Application, Infrastructure, Domain unit and Web functional suites remain green |

The pipeline tests use explicit doubles for authorization/audit ports and do not claim real
transaction or database behavior. HTTP probes are test-only `/__tests/` routes, not new business APIs.
Unknown faults still use the existing safe generic 500 path, covered by the existing Web suite.

## 3. Final verification

| Check | Result |
| --- | --- |
| Release solution build | Passed; 0 warnings, 0 errors |
| Domain unit | 28 passed |
| Application unit | 240 passed |
| Infrastructure unit | 37 passed |
| Web functional | 50 passed |
| Total infrastructure-free tests | **355 passed**, including 34 additions relative to C0 |
| Business OpenAPI recapture | 46 operations / 35 paths / 52 schemas; byte-for-byte identical to C0 |
| Application functional / Infrastructure integration | Not rerun for C1: Docker engine preflight remains unavailable; no PostgreSQL acceptance claimed |

OpenAPI SHA-256: `7A2D37086D617C0AE03937242784661F11CA363F6C08FD422AC8560545DCBAFB`.
The C0 snapshot remains unchanged; the C1 capture is ignored
`artifacts/contract-baselines/c1-openapi.json`.

Commands executed for the final code state:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore -v minimal
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --logger 'trx;LogFileName=application-unit.trx' --results-directory artifacts/test-results/result-handling-c1
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build --logger 'trx;LogFileName=domain.trx' --results-directory artifacts/test-results/result-handling-c1
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --logger 'trx;LogFileName=infrastructure-unit.trx' --results-directory artifacts/test-results/result-handling-c1
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --logger 'trx;LogFileName=web-functional.trx' --results-directory artifacts/test-results/result-handling-c1
./scripts/capture-result-contract-baseline.ps1 -OutputPath artifacts/contract-baselines/c1-openapi.json
docker info --format '{{.ServerVersion}}'
```

Final TRX reports are under ignored `artifacts/test-results/result-handling-c1`. Docker preflight
could not connect to `dockerDesktopLinuxEngine` (pipe unavailable). C0 already records both suites'
Aspire setup failures; C1 does not relabel those historical attempts as new execution. No infrastructure
configuration or security boundary was weakened.

## 4. Checkpoint acceptance

- [x] Shared outcomes and focused invariant tests implemented.
- [x] Central Web mapping preserves current Problem Details behavior.
- [x] Observability recognizes returned failure without serializing sensitive metadata.
- [x] Constrained temporary bridge converts only recognized semantic failures with a typed factory.
- [x] Legacy and unexpected-failure paths retained.
- [x] Actual DI behavior closure and ordering verified.
- [x] Legacy and new error responses proven equivalent for unchanged cases.
- [x] Cancellation, rejected outcomes, and unexpected failures retain distinct observability.

C2 must migrate mutation owners together with their callback contracts. This checkpoint does not
establish PostgreSQL rollback/atomicity evidence for outcome-based mutations; those acceptance gates
remain open for the module checkpoints.
