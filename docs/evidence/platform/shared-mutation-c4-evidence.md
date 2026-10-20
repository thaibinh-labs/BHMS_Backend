# Shared mutation C4 compatibility and guidance evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Application / shared mutation execution |
| Authority | [Accepted decision](../../implementation/decisions/shared-mutation-execution.md); [implementation plan](../../archive/plans/shared-mutation-execution-plan.md) |
| Last reviewed | 2026-10-20 (C4 execution; historical observations below) |

## Scope and observations

Execution date: 2026-10-20, Windows/.NET 10, local working tree containing the staged C1–C3
implementation. C4 changes tests and maintained documentation; production source is unchanged.
The existing index was preserved and C4 changes remain unstaged.

- `ApplicationError.CurrentVersion`, the optional `ApplicationErrors.Concurrency` parameter,
  and Web conditional serialization remain intact. Generic constructor/factory tests retain
  explicit-version coverage. The HTTP suite now also verifies that a shared concurrency error
  without a version omits the field, with the same 409/code/content type and private-metadata
  exclusions. The existing explicit-version serialization test has a compatibility-specific name.
- A source audit using `rg -n 'CurrentVersion|currentVersion' src` found only the shared error
  model/factory and conditional Web serializer. Current mutation producers supply no version.
  Existing mutation tests assert absence for Properties/hierarchy, Users, Access, and technical
  Identity translation; successful and expected input versions remain covered and unchanged.
- Result/API and contributor guidance now distinguish generic compatibility from current mutation
  output. Audit guidance assigns lifecycle/cleanup/retries to the executor and business policy,
  locks, invalidation, snapshots, and success-audit staging to modules. Account, Access, hierarchy,
  and application-overview guidance were reviewed against their already updated C2/C3 contracts.
- The accepted decision and current guidance document neutral technical conflicts, explicit stale
  and recognized duplicate denials, fixed attempt limits, version-free errors, and deliberate
  reload/reconciliation before resubmission. Historical evidence and stored audit records remain
  unchanged. No frontend implementation or verification is claimed.
- The executable traceability supplement links specific tests and dated C2/C3 database evidence;
  unrelated Room, future-module, and Stage 2 release acceptance remains open.

## Commands and results

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 334 passed; zero failed/skipped |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 70 passed; zero failed/skipped |
| `dotnet csharpier check .` | Passed; 385 files checked |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed; 69 pages, 481 local targets, zero errors/warnings |
| `git diff --check` and `git diff --cached --check` | Passed |

## Limits and follow-up

C4 does not rerun PostgreSQL suites, Infrastructure unit/integration suites, or frontend/live
acceptance. The [C3 record](shared-mutation-c3-evidence.md) retains the earlier 237 Application
PostgreSQL test-body results; they are not a new C4 run. C5 remains open for consolidated final
acceptance, including Infrastructure integration and final review. No endpoint, schema, migration,
permission, persisted audit shape, retry policy, or dependency was introduced in C4.
