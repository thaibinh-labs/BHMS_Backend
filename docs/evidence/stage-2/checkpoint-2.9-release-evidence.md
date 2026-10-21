# Checkpoint 2.9 Stage 2 release evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Properties / backend engineering |
| Authority | [Stage 2 traceability](../../implementation/traceability/stage-2-traceability-checklist.md); [Room contract](../../integration/properties/room-contract.md) |
| Last reviewed | 2026-10-20 (local implementation and executable verification) |

## Execution context

Local execution on 2026-10-20, baseline `bcfc8ef` plus uncommitted changes. Windows, .NET SDK
10.0.400, Docker Engine 29.6.2, EF 10.0.5 and CSharpier 1.3.0. PostgreSQL bodies use isolated Aspire
databases. No production data, deployment or frontend validation was involved.

## Commands and results

`dotnet build BHMS_Backend.slnx -c Release --no-restore` passed with zero warnings/errors. Each
project runs sequentially with `dotnet test tests/<project> -c Release --no-restore --no-build
--logger trx --results-directory artifacts/test-results/stage-2-final/<project>`.

| Project | Passed | Failures / exclusions |
| --- | ---: | --- |
| Domain.UnitTests | 48 | 0 |
| Application.UnitTests | 343 | 0 |
| Infrastructure.UnitTests | 57 | 0 |
| Web.FunctionalTests | 73 | 0 |
| Application.FunctionalTests | 349 | 0 |
| Infrastructure.IntegrationTests | 22 | 0; two explicit large-volume benchmarks excluded |

The initial unit run exposed missing context registration in an infrastructure-free pipeline test
fixture after Room resource authorization added its context dependency. The fixture now uses a
mocked application context; the full Application unit suite passed. The final affected-suite rerun passed and
also verifies the additional hidden-parent disclosure and stale lifecycle assertions.

Verification commands:

- `dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build`: no model changes since the latest migration.
- Generated/reviewed migration SQL from `20261020131852_RoomHierarchy` to `20261020135458_RoomLifecycleAudit` with the same EF arguments and `--output artifacts/migrations/room-lifecycle-audit.sql`. Up/Down only replace the existing audit snapshot check; no data rewrite or old migration edit.
- `dotnet csharpier check .` passed for 425 files.
- `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` passed.
- `pwsh -File scripts/Test-Documentation.ps1` passed with zero errors/warnings; validator fixtures passed all 25 cases.
- `git diff --check` passed; scope review preserved existing migrations, current creation contracts and downstream exclusions.

All six suites passed: 892 executed tests, no failures. Two explicit benchmark cases were excluded.
The final rerun was limited to the Application/Web suites affected by hidden-resource normalization
and two additional stale lifecycle cases. Other suite results remain from the same implementation
with no intervening changes to their tested boundaries.

## Release-gate mapping

| Row | Executable evidence |
| --- | --- |
| S2-29-01 | `FullStage2MigrationShouldApplyFreshOrPreserveStage1IdentityAndAudit`: empty database and upgrade from last Stage 1 `GuidEntityKeys`, preserving Identity/audit rows; repeat apply and model checks |
| S2-29-02 | `RestartShouldPreserveDataAndKeepSeedIdempotent`: dispose/recreate Web hosts; Room/hierarchy IDs and versions, assigned scope, access revision and seed mapping counts survive; restarted mediator reads Room as the assigned user |
| S2-29-03 | `ConcurrentNormalizedDuplicatesShouldHaveOneCreatedAndOneDuplicate` for Property, Building, Floor and Room |
| S2-29-04 | `ConcurrentUpdatesWithOneVersionShouldCommitOneValueAndOneSuccessAudit` |
| S2-29-05 | Existing hierarchy/Room creation races plus `ParentClosureVersusReactivationOrRelocationShouldPreserveActiveAncestry` |
| S2-29-06 | `RevocationOrCapabilityReductionShouldWaitForAuthorizedMutationThenRejectFreshWrites`: observe PostgreSQL lock wait, release/commit the in-flight write, then reject new writes using fresh authority |
| S2-29-07 | Room/OpenAPI response/request shape tests, `ResultArchitectureTests`, existing Problem Details tests, mutation status/error/version and read non-disclosure tests |
| S2-29-08 | `RoomAuditsShouldFilterByAuthoritativePropertyResourceAndActionAndMaskCommercialChanges` |
| S2-29-09 | Existing Application logging/audit tests, `ObservabilityContractTests`, safe Problem Details tests, minimized Room denials and commercial audit masking |
| S2-29-10 | `HealthyPostgreSqlShouldMakeReadinessAndLivenessHealthyWithRoomsRegistered`; `WebSecurityAndHealthTests.DatabaseFailureShouldOnlyFailReadiness` |
| S2-29-11 | Release build, all six suites, EF/model/SQL, formatter, documentation and diff verification |
| S2-29-12 | Acceptance mapping below and the Stage 2 executable traceability ledger |

## Business acceptance and exclusions

| Acceptance | Stage 2-owned evidence | Deferred owner |
| --- | --- | --- |
| AC-MG01-001 | Property-only creation and availableOnly Room search | None for Stage 2 |
| AC-MG01-002 | Building/Floor creation, authoritative relationships, branch rejection and nullable read locations | None for Stage 2 |
| AC-MG01-003 | Property-wide normalized duplicates, commercial validation, no partial writes and database checks | None for Stage 2 |
| AC-MG01-004 | Current Room rent updates only its proposal boundary | Actual Contract snapshot persistence comparison: MG-03 |
| AC-MG01-005 | Canonical status/transition guard and availability exclusion contract | Production Contract/Occupancy transitions and eligibility: MG-02/MG-03 |
| AC-MG01-006 | Available/inactive lifecycle, hidden/read access, parent guards and pending/occupied rejection contract | Real active Contract/current Occupancy dependency proof: MG-02/MG-03 |
| AC-MG06-001 | Owner/contextual staff/custom-role Property/Room scope, mutation and audit isolation | Contract/Invoice access: their owning stages |

State fixtures for pending/occupied do not implement those downstream workflows. Current occupant
count remains unavailable/null; Occupants/Contracts/Meters are absent. Explicit million/ten-million-row
benchmarks, frontend integration, production rollout and external AutoMapper license acceptance
remain separate. Local completion is not a production deployment certificate.
