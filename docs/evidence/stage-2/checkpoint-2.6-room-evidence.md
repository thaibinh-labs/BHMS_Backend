# Checkpoint 2.6 Room creation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Properties / backend engineering |
| Authority | [Stage 2 traceability](../../implementation/traceability/stage-2-traceability-checklist.md); [Room contract](../../integration/properties/room-contract.md) |
| Last reviewed | 2026-10-20 (implementation and local verification) |

## Execution context

Executed on 2026-10-20 against baseline `af90fd4` plus the uncommitted checkpoint 2.6 change.
Windows, .NET SDK 10.0.400, Docker Engine 29.6.2, repository-pinned EF 10.0.5 and CSharpier 1.3.0.
PostgreSQL tests provision isolated Aspire databases; no production database was used.

## Commands and results

Build: `dotnet build BHMS_Backend.slnx -c Release --no-restore` passed with zero warnings/errors.
Each project uses `dotnet test tests/<project> -c Release --no-restore --no-build --logger trx`.
Full-suite TRX files are local artifacts under `artifacts/test-results/room-checkpoint-2.6/<project>`.

| Project | Passed | Failed / skipped | Boundary |
| --- | ---: | --- | --- |
| Domain.UnitTests | 47 | 0 / 0 | Pure invariants and lifecycle |
| Application.UnitTests | 340 | 0 / 0 | Results, authorization cleanup, audit catalog/visibility |
| Infrastructure.UnitTests | 57 | 0 / 0 | Infrastructure-free adapter/configuration checks |
| Web.FunctionalTests | 73 | 0 / 0 | HTTP, OpenAPI, mapping and safe binding errors |
| Application.FunctionalTests | 304 | 0 / 0 | Real PostgreSQL workflows |
| Infrastructure.IntegrationTests | 18 | 0 / 2 explicit benchmarks | Real PostgreSQL adapter/migration checks |

The initial focused Room run found omitted required JSON members returning 500. The Web handler
now maps framework binding failures with status 400 to safe validation Problem Details. All six
full suites then passed: 839 tests with no failures. The Infrastructure suite excludes its two
explicit million/ten-million-row benchmark cases; these are not included in the passing count.

Additional verification:

- EF `migrations has-pending-model-changes` passed: no changes since the last migration.
- Generated and reviewed SQL for `20261012083009_AuditDeniedReadIndexes` through
  `20261020131852_RoomHierarchy`, using the documented Infrastructure/Web/context arguments and
  `--configuration Release --no-build`. The local artifact is `artifacts/migrations/room-hierarchy.sql`.
  The migration adds only Rooms, its keys/checks/indexes and migration history. `xmin` uses the
  PostgreSQL system column; existing data/tables are not rewritten. Down drops only Rooms.
- `dotnet csharpier check .` passed.
- `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` passed.
- `pwsh -File scripts/Test-Documentation.ps1` passed: 72 pages, zero errors/warnings.
- `pwsh -File scripts/Test-Documentation.Tests.ps1` passed all 25 fixtures, including read-only checks.
- `git diff --check` passed; scope review preserved historical migrations and downstream deferrals.

## Acceptance mapping

| Traceability | Executable evidence |
| --- | --- |
| S2-26-01–02 | `RoomTests`: VND/amount, area bounds/precision, capacity, text, initial states and forbidden lifecycle states |
| S2-26-03–05 | `RoomCreationTests.ScopedManagerShouldCreateRoomWithAuthoritativeBranchAndOneAudit`: all three branches and both initial statuses |
| S2-26-06–07 | `InvalidBranchesShouldNotCreateOrDiscloseHierarchy`, `AnyInactiveSelectedAncestorShouldPreventEitherInitialState`, and PostgreSQL composite/check bypass tests |
| S2-26-08–10 | Duplicate-across-Building, cross-Property reuse, invalid field/number/missing-member and contextual capability/scope tests in `RoomCreationTests` |
| S2-26-11 | `RoomConstraintsCompositeKeysIndexesAndXminShouldProtectDatabaseWrites` and `RoomPropertyAndBuildingReferencesShouldRestrictParentDeletion` |
| S2-26-12 | Response/persisted version and audit checks, plus audit-stage and post-save rollback injection in `RoomCreationTests` |
| S2-24-04/05/08; S2-25-06/11 | `RoomHierarchyTests`: non-inactive descendants, bottom-up inactive closure, minimized denials and three coordinated parent/create races; existing lifecycle scope/version/ancestor tests |
| Migration acceptance | `RoomMigrationShouldApplyFreshOrUpgradeAndPreserveDataOnReapplyAndRestart`: fresh database and populated pre-Room upgrade, repeat apply and context restart |

## Limits

Room reads, updates and lifecycle HTTP commands remain in checkpoints 2.7–2.8. The creation
Location does not yet resolve to a Room GET. The availability-search clause of `AC-MG01-001`
remains open, as do Stage 2 release-gate rows. Domain transition tests do not claim downstream
Contract/Occupancy implementation. Pending/occupied parent guards use persisted test states, not
invented production transitions. Context restart evidence is not a Web restart/seed acceptance test.
Frontend, production deployment, benchmarks, and downstream-module acceptance were not run.
