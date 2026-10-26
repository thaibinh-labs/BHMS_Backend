# Audit read architecture refactoring verification

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Audit / Application read use cases |
| Authority | User-approved architectural refactoring proposal; [shared audit architecture](../../architecture/audit-core-implementation.md); current source and executed checks |
| Last reviewed | 2026-10-26 (local refactoring verification; no deployment) |

## Baseline and scope

Execution date: 2026-10-26. Baseline: main at `5261f0b`, initially clean. The baseline Release
solution build passed with zero warnings/errors and all 412 Application unit tests passed.
A new literal v1 cursor compatibility test also passed against the original implementation
before the production refactor (four focused cursor tests passed).

Queries, handlers and validators now live under `Application/Audit/Queries/<UseCase>` while
preserving existing type names and namespaces. `AuditReadAccess` owns reader authorization and
revision checks; `AuditSearchNormalizer` owns filter defaults and protected continuation handling.
The old session and aggregate declaration files are removed. DTOs, stored evidence, filters,
identity batches, cursor contracts and the read port have separate responsibility-based files.
Composition and direct handler construction in tests use the extracted collaborators.

The canonical nested summary example and detail endpoint redaction description are corrected.
Shared architecture and Result guidance describe the extracted responsibilities. C0 source alias
links follow their successor locations with an explicit relocation note; historical outcomes and
inventory line references remain unchanged.

No business producer, mutation executor, audit writer, SQL adapter, identity eligibility rule,
Web payload/schema, migration, model snapshot, stored event or retention policy is changed.

## Compatibility checks

- An independent literal serialized v1 event cursor is protected with the existing
  `BHMS.AuditRead.Cursor.v1` purpose. Decoding and re-encoding preserve its exact payload,
  contextual identifiers and subsecond timestamp precision.
- Cursor-only Property authorization coverage now exercises both event and actor handlers,
  rejecting inaccessible continuation Properties before the store is called.
- Existing normalization tests use only clock/codec dependencies. Existing revision and
  enrichment-race tests use the extracted access collaborator and retain their assertions.
- A one-time source comparison verified all 24 relocated request, validator, DTO, cursor and
  port declarations match the baseline, ignoring layout/comments. Both extracted method bodies
  and all four handler flows also match after accounting for collaborator substitution/layout.

## Executed verification

Release commands ran from the backend root on Windows. Database suites use isolated Docker/Aspire
PostgreSQL. Test projects run sequentially following the repository testing strategy.

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed, zero warnings/errors |
| `dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build` | 68 passed |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 413 passed |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 70 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 121 passed |
| `dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build` | 35 passed; two explicit volume benchmarks not run |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | 357 passed |
| `dotnet csharpier check .` | Passed, 485 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build` | No pending model changes |
| `pwsh -File scripts/Test-Documentation.Tests.ps1` | 25 fixtures passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed, zero errors/warnings |
| `git diff --check` | Passed |

The EF model comparison used a process-local connection descriptor without credentials and did not
connect to a database. Real adapter/migration checks are provided by the PostgreSQL test suite.

## Release and evidence limits

No production deployment, frontend changes, authenticated live browser acceptance, production
database access, rollback rehearsal or large-volume benchmark is included. Existing nested-v1
cutover acceptance remains separate. The cursor fixture verifies payload/purpose compatibility,
not deployed Data Protection key persistence. Existing instances still need the same protected
key ring and application discriminator. Revert the backend artifact for application rollback;
no data rollback or audit-history rewrite is required.

Unchanged SQL and existing historical benchmark results do not certify current production capacity.
Future storage, retention or external delivery changes require their own approved requirements.
