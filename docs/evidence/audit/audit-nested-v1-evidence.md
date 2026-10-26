# Audit nested v1 response verification

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Audit / Backend and frontend integration |
| Authority | [Approved implementation plan](../../implementation/plans/audit-business-readability-plan.md); current source and executed local checks |
| Last reviewed | 2026-10-25 (local implementation and verification; no deployment) |

## Baseline and change

Branch main, baseline HEAD b6f765f plus existing uncommitted actor-name/label work. This change
preserves that work and introduces the approved coordinated breaking v1 response. No commit,
production deployment, database migration, snapshot backfill or mutation-producer change is included.

The [canonical API contract](../../integration/audit/audit-read-api-contract.md) defines nested
actor/resource/property and actorAccessSnapshot.isRedacted. Routes, flat request filters, cursor
version, page envelopes and authorization/error behavior remain unchanged. Backend and frontend
must cut over and roll back together; old loaded frontend bundles require reload. Event/detail
query keys carry nested-v1 to isolate incompatible cached values.

## Executed checks

Commands ran from the backend root on 2026-10-25, using Release builds and isolated Docker/Aspire
PostgreSQL for the database suites. No production database or live frontend credentials were used.

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed, 0 warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 412 passed |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 69 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 121 passed |
| `dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build` | 35 passed; two explicit volume benchmarks not run |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | 357 passed, including actor/current-identity revision races in list/detail and nested Room HTTP assertions |
| `dotnet csharpier check .` | Passed, 469 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed, 0 errors/warnings |
| `pwsh -File scripts/Test-Documentation.Tests.ps1` | 25 fixtures passed |
| `git diff --check` in both checkouts | Passed |

Frontend verification is recorded separately: 848 tests across 76 files passed; type checks,
38 architecture-boundary checks, production build and production-artifact checks passed.
Lint passed with 0 errors and 62 tooling warnings outside the changed Audit files. All 25 Audit browser scenarios passed in the final combined run.

Development failures were corrected before the final checks: an invalid protected/inactive-role
fixture was replaced with valid separate roles, a cancellation assertion now accepts standard
TaskCanceledException propagation, old flat-field assertions were migrated, and the provider
projection issue below was fixed. A focused workflow initially exceeded its 5-second budget;
its exact-code input helper now uses a user paste operation, and the complete default test:ci
command passed without increasing test timeouts.

## Coverage and findings

- Web mapping/serialization/OpenAPI tests assert nested summary members and absence of old flat
  aliases, separate historical actor access, nullable current values, System/global/missing IDs,
  identical list/detail summary shapes and unchanged metadata.
- Application tests cover exact known successful targets, unsupported/mismatched/global context,
  audit-only fallback, contextual User/Role capabilities, deduplication, no empty lookup,
  lookahead exclusion, access revision invalidation after enrichment and fault/cancellation paths.
- A regression test prevents successful rows sharing a target key from enriching denied/unknown rows.
- Real PostgreSQL identity tests execute all six type projections in exactly six SQL commands,
  check ownership/membership, protected/shared/local/inactive roles, inactive/missing/blank Users,
  P/Q/global separation, membership removal and current renames. No credential columns are selected.
- PostgreSQL found a LINQ set-operation translation issue during development. User/Role UNION inputs
  now use server projections before final record construction; the corrected adapter test passed.
- Frontend required schemas, contextual validation, recorded/current precedence, nested access
  notices, navigation and query-key ownership are covered by tests. Positive current-label browser
  coverage uses synthetic MSW data and verifies no directory lookups.

## Evidence limits and release gate

PostgreSQL tests use isolated Aspire fixtures. Frontend browser tests use MSW; they do not prove
an authenticated browser against the backend. Production deployment, controlled cutover/client
reload, paired rollback rehearsal and approved live Owner/delegated/audit-only journeys remain open.
The reader revision recheck does not establish a shared database snapshot of names/membership.
Large-volume explicit benchmarks are not executed. Prior historical usability evidence retains its
original response and execution dates and does not certify this replacement.

See the [frontend verification record](../../../../BHMS_Frontend/docs/evidence/audit-nested-v1-verification.md).
