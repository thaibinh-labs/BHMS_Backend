# Shared mutation execution — C3 evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Users and Access execution |
| Authority | [Repository instructions](../../../AGENTS.md); [accepted decision](../../implementation/decisions/shared-mutation-execution.md); [implementation checklist](../../archive/plans/shared-mutation-execution-plan.md) |
| Last reviewed | 2026-10-20 (historical C3 execution; unit/Web and Application PostgreSQL suites passed) |

## Execution context

Scope: C3, on baseline commit `1e3fba4` plus the pre-existing staged C1/C2 work.
Environment: Windows/PowerShell, .NET 10 Release, Docker Server 29.6.2, PostgreSQL through
the existing Aspire Application functional fixture. The index was preserved; C3 edits are unstaged.

Users and Access now delegate transaction lifecycle, tracking reset, retry, and independent
denial completion to the shared executor. The thin account runner retains ordered user locks
and Owner/self-service authorization. Access retains its direct ports, visibility-first
checks, resource locks, invariants, invalidation, and intermediate saves. Denial preparation
uses metadata captured inside the attempt and performs no database reads after rollback.

Known business revision reasons are marked with the typed stale helper. Identity and raw EF
concurrency are neutral, immediate, unaudited conflicts. Users/Access permit three total
serialization/deadlock attempts; exhaustion is a neutral conflict. All mutation conflicts omit
versions, while input and successful response revisions remain intact. Role and account creation
IDs remain stable across retries, with fresh entity state and authority reads per attempt.

## Commands and results

Executed from the repository root on 2026-10-20:

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 334 passed; 0 failed/skipped |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 57 passed; 0 failed/skipped |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 69 passed; 0 failed/skipped |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | 237 passed; 0 failed/skipped; actual PostgreSQL bodies ran |
| `dotnet csharpier check .` | Passed |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed; 0 errors/warnings |
| `git diff --check` | Passed |

The full Application functional command also used `--logger 'trx;LogFileName=application.trx'`
and `--results-directory artifacts/test-results/shared-mutation-c3`. This ignored local TRX
records executed cases; it is not a generated contract snapshot.

The focused PostgreSQL persistence run passed 15 test bodies, covering injected failures after
real account Identity saves, account success-audit saves, and role saves, plus the existing
role-name constraint race and independent denied-audit failure path.

CSharpier initially encountered Windows mapped-file truncation locks. Formatting was completed
using the same pinned CSharpier over stdin and atomic source replacement; the final formatter
check, rather than that workaround alone, determines formatting acceptance.

## Acceptance and limitations

Application unit tests exercise raw versus explicit concurrency, neutral exhaustion, repeated
lock acquisition and actor authorization, onboarding ID reuse, cancellation, and denial faults.
Infrastructure unit tests preserve other Identity error classification while checking that
`ConcurrencyFailure` has no denial reason or version. Web tests resolve the full scoped DI graph
and preserve HTTP/Problem Details behavior.

PostgreSQL persistence probes inject recognized SQLSTATE failures after actual saves to verify
rollback/replay, stable IDs, final revisions, and zero technical denials. Such injected failures
do not establish production deadlock frequency or timing; real race and invariant tests in the
application suite provide separate evidence for their own scenarios.

No endpoint, schema, migration, credential policy, or persisted historical event was changed.
Generic optional version construction and serialization remain supported. C4/C5 review,
Infrastructure integration coverage, live frontend integration, and deployment are not closed
by this checkpoint alone.
