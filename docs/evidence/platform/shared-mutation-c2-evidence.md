# Shared mutation execution — C2 evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Properties mutation execution |
| Authority | [Repository instructions](../../../AGENTS.md); [accepted decision](../../implementation/decisions/shared-mutation-execution.md); [implementation checklist](../../archive/plans/shared-mutation-execution-plan.md) |
| Last reviewed | 2026-10-20 (historical C2 execution; focused PostgreSQL checks passed) |

## Execution context

Scope: C2 only, following the staged C1 foundation on baseline commit `1e3fba4`.
Environment: Windows/PowerShell, .NET 10 Release, Docker Server 29.6.2, PostgreSQL through
the existing Aspire Application functional fixture. The pre-existing staged C1 changes
were preserved; C2 edits remain unstaged.

All nine Property/Building/Floor commands now use the Properties execution profile.
Hierarchy access/parent loading and captured denial draft preparation are module helpers.
Domain guards and success snapshots remain in handlers; DTO mapping runs after commit.
Removed obsolete rejection helpers, the Property error wrapper, and conflict recovery reads.
Added the six agreed stale/duplicate reasons without modifying historical events or schema.

## Commands and results

Executed from the repository root on 2026-10-20:

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 331 passed; 0 failed/skipped |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 57 passed; 0 failed/skipped |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 69 passed; 0 failed/skipped |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter 'FullyQualifiedName~BHMS_Backend.Application.FunctionalTests.Properties'` | 85 passed; 0 failed/skipped; actual PostgreSQL test bodies ran |
| `dotnet csharpier check .` | Passed |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed; 0 errors/warnings |
| `git diff --check` | Passed |

The final PostgreSQL command also used `--logger 'trx;LogFileName=properties-final.trx'`
and `--results-directory artifacts/test-results/shared-mutation-c2`; that ignored local TRX
records the executed cases. No generated report is committed as a contract snapshot.

The first PostgreSQL Properties run executed 85 test bodies: 84 passed and one pre-existing
OpenAPI assertion failed. It expected an Application `PagedResult` schema name, while current
Web contracts use `PageResponseOf...`. The test now asserts the Web-owned schema prefix and
retains its exact response-field and paging-default checks. No production schema was changed.

## Acceptance and limitations

New PostgreSQL cases exercise successful create/update/deactivate/reactivate responses for all
three resources, comparing returned versions to persisted `xmin` values and checking one
atomic success audit. Six stale update/lifecycle cases check unchanged persisted versions,
absent conflict `currentVersion`, and one minimized denial with the correct resource reason.

Updated provider tests check duplicate rollback with independent denial, technical concurrency
after a real intermediate save with no denial, stale no-ops, and context reuse after rollback.
A decorated context rejects post-cleanup resource reads to detect enrichment queries. Existing
scope, ancestry, lifecycle, rollback-injection, and parent/child race tests remain in the suite.
Unit cases cover all nine capability denials, independent denial failures, and one-attempt
technical contention before any entity read.

Users/Access are not migrated; their current conflict/version behavior remains until C3.
Whole-initiative C5, PostgreSQL Identity/account acceptance, Room, live frontend behavior, and
deployment are not closed by C2 evidence. No migrations or public routes were changed.
