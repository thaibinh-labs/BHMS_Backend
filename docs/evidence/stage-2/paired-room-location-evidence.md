# Paired Room location implementation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Properties / backend engineering |
| Authority | [DEC-021 amendment](../../../../BHMS_Specifications/00-foundation/decision-log.md#approved-amendment--2026-10-30-paired-room-location); [Room contract](../../integration/properties/room-contract.md) |
| Last reviewed | 2026-10-30 (implementation and verification in this development checkout) |

## Change and baseline

Backend started at `0385331` with a clean working tree. The sibling Specifications checkout contained unrelated
work; only the approved DEC-021 amendment and owning Room specification were edited for this change.
Frontend files were not changed. No existing application database was inspected or reset.

Room creation/update now requires either neither location ID or both non-empty IDs. Domain and
Application share the pair predicate. Pair errors retain `FloorId`; empty IDs retain their own
field. The optional boolean `independentOnly` defaults false; true adds both SQL null predicates
before count/page projection and rejects either location ID under `IndependentOnly`.

The generated `RequirePairedRoomLocation` migration replaces only the location check. It preserves
composite foreign keys, restrictive deletes, indexes and `xmin`, and contains no cleanup SQL.
Runtime OpenAPI documents the filter and pair requirement. Existing request/response shapes,
authorization, mutation execution, audit and concurrency policies remain unchanged.

## Test mapping

- `RoomTests` / `CanonicalValueTests`: domain pair/empty-ID validation and unchanged state after rejection.
- `RoomLocationValidationTests`: identical write validators, field paths, empty IDs and filter combinations.
- `RoomCreationTests` / `RoomMutationTests`: both legal shapes, both half-pairs, scoped branches,
  independent/floor and between-floor/building relocations, audit/version/rollback regression;
  repeated Development seeding preserves both location shapes and their versions in a new DI scope.
- `RoomReadTests`: default/false/true, exact filtered multi-page totals, empty out-of-range page,
  other filters, explicit Property scope, malformed boolean and contradictory filter field.
- `RoomContractTests`: runtime OpenAPI optional boolean/default and unchanged Web schemas.
- `RoomPersistenceTests`: PostgreSQL half-pair/relationship/uniqueness/delete/`xmin` enforcement;
  fresh and valid populated upgrade from the preceding migration, repeat apply/restart, incompatible
  row rejection without conversion, transaction rollback, Down restoration and reapply.

Building-only race fixtures no longer describe a valid write. Property/Floor Serializable races
remain covered. Building closure is tested as a lifecycle conflict while its required Floor is
active, followed by successful Room reactivation/relocation under the still-active branch.
Existing bottom-up hierarchy closure tests continue to cover Building and Property ancestors.

## Executed verification

All commands below ran on 2026-10-30. The installed .NET SDK was `10.0.400`; the Docker server
reported `29.6.2`. Database suites provisioned PostgreSQL through the existing Aspire TestAppHost.

- `dotnet tool restore` and `dotnet restore BHMS_Backend.slnx`: passed.
- Standard SDK `ResGen.exe` regenerated the typed Property message Designer from `.resx`.
- `dotnet build BHMS_Backend.slnx -c Release --no-restore`: passed, zero warnings/errors.
- The six projects below ran sequentially with
  `dotnet test tests/<project> -c Release --no-restore --no-build --logger
  "trx;LogFileName=<project>.trx" --results-directory artifacts/room-location/test-results`.

| Project | Passed | Result |
| --- | ---: | --- |
| Domain.UnitTests | 74 | Passed |
| Application.UnitTests | 456 | Passed |
| Infrastructure.UnitTests | 70 | Passed |
| Web.FunctionalTests | 121 | Passed, including architecture and runtime OpenAPI guards |
| Application.FunctionalTests | 361 | Passed, including repeated Development seed preservation |
| Infrastructure.IntegrationTests | 36 | Passed; two explicit large-volume Audit benchmarks excluded |

An initial Domain run found an old building-only predicate assertion. That assertion and the
resource-consumer expectation were updated for the approved rule before the passing runs above.
Application.FunctionalTests was rerun after adding the final seed-preservation test: all 361 passed.
The final six-project total is 1,118 passed tests; the two explicit Audit benchmarks were not run.

- `dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project
  src/Web --context ApplicationDbContext --configuration Release --no-build`: no pending changes.
- `dotnet ef migrations script RoomLifecycleAudit RequirePairedRoomLocation` with the same EF
  project/context options and `--idempotent --output artifacts/room-location/paired-location-up.sql`:
  passed; reviewed transaction-wrapped constraint replacement and migration-history insertion only.
- Reverse `dotnet ef migrations script RequirePairedRoomLocation RoomLifecycleAudit` with output
  `artifacts/room-location/paired-location-down.sql`: passed; reviewed restoration of the former check.
  Design-time commands used process-local configuration without connecting to an application database.
- `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore
  --verify-no-changes`: passed.
- `dotnet csharpier check .`: failed on the existing formatting of
  `src/Application/Access/Auditing/AccessAuditReferenceEnricher.cs` around line 127. That file is
  unchanged from baseline (`git diff --exit-code -- <file>` passed), so no unrelated fix was made.
  CSharpier checks over all changed/new C# paths passed (19 non-excluded files); generated files
  remain covered by the repository's existing formatter exclusions.
- `powershell -NoProfile -File scripts/Test-MessageResources.ps1`: passed, 112 values/7 catalogs.
- `pwsh -File scripts/Test-Documentation.ps1`: passed, 93 pages/732 targets, no errors/warnings.
- `pwsh -File scripts/Test-Documentation.Tests.ps1`: passed, all 25 read-only validator fixtures.
- `git diff --check`, including the two touched Specifications paths: passed.

TRX files, generated SQL and resource-build artifacts remain under ignored `artifacts/room-location`;
they contain synthetic test data only and are not committed as application data exports.

## Acceptance limits and development rollout

Use a fresh disposable development database or separately reset an explicitly identified development
database before applying the constraint when incompatible rows exist. Restarting the persistent
AppHost container does not reset data. Migration failure never normalizes or deletes Room locations.
Preserve the existing migration/seed environment ownership in the
[migration runbook](../../operations/database-migrations.md).

This evidence does not establish production deployment, production data integrity, live frontend
acceptance, or backward compatibility for building-only writers. Frontend independent browsing
requires this filter-capable backend; older backends may silently ignore unknown query parameters.
