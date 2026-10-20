# Shared mutation execution — C1 evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Application mutation execution |
| Authority | [Repository instructions](../../../AGENTS.md); [accepted decision](../../implementation/decisions/shared-mutation-execution.md); [implementation checklist](../../archive/plans/shared-mutation-execution-plan.md) |
| Last reviewed | 2026-10-20 (historical C1 execution; PostgreSQL not run) |

## Execution context

Scope: C1 only. Added shared lifecycle components, classifier detection, scoped registration,
and focused Application/Infrastructure/Web tests. Existing handlers do not call the executor.
Baseline: commit `1e3fba4`, Windows/PowerShell, .NET 10 Release. The pre-existing documentation
index edit and untracked plan were preserved and extended.

## Commands and results

Executed on 2026-10-20 from the repository root:

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 323 passed; 0 failed/skipped |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 57 passed; 0 failed/skipped |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 69 passed; 0 failed/skipped |
| `dotnet csharpier check .` | Passed |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed; 0 errors/warnings |
| `git diff --check` | Passed |

An initial cancellation test asserted exception object identity through Shouldly's async
helper, which returned `TaskCanceledException`. The corrected assertion awaits the operation
and checks cancellation/token propagation and transaction cleanup. Final suites above pass.

No PostgreSQL suite was run: C1 adds an unused foundation and composition registration.
Actual handler/provider acceptance remains assigned to later checkpoints.

## Acceptance and limitations

Application unit tests cover success-only persistence, post-commit projection, rejection
cleanup, independent denial, attempt profiles, fresh attempt state, cancellation, raw
concurrency, unknown failures, and cleanup/audit fault propagation. Infrastructure tests
exercise real classifier logic on synthetic EF/Npgsql exceptions without external I/O.
Web composition tests resolve scoped execution alongside existing mutation coordinators.

No handler migration, new module reason strings, API change, resolver, database model change,
or migration is part of C1. Unit mocks and synthetic faults do not establish PostgreSQL
transaction/race behavior. C2–C5 and database acceptance remain open.
