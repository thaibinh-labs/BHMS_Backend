# Contract values centralization evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Implementation plan](../../archive/plans/contract-values-centralization-plan.md); [owning guide](../../development/contract-values-and-validation.md); current source |
| Last reviewed | 2026-10-23 (final local verification passed) |

## Execution context

Local Windows checkout, .NET SDK 10.0.400, Docker Engine 29.6.2. The checkout already contained
an extensive uncommitted error-message migration; this work preserves that baseline. An ignored
`artifacts/centralization-baseline.json` captured 341 source/project files before edits.
No migrations or snapshots were changed.

## Inventory and dispositions

The [baseline occurrence inventory](contract-values-inventory.csv) records original locations for
canonical values, explicit validation paths, resource labels, provider identifiers, audit markers
and repeated semantic limits. It contains 217 occurrences across 76 baseline files and was extracted from the captured source, excluding generated
files and migration history. Locations describe the baseline, not the final line numbers.

Shared status/currency/role vocabulary is owned in Domain constants. Module-specific Room values
remain with Room. Application owns field catalogs, resource labels, request limits and audit
formats. Infrastructure owns provider identifiers and separate storage bounds. Web owns HTTP and
OpenAPI identifiers. Shared owns service and health-check identifiers.

Remaining literals have these dispositions:

| Category | Disposition |
| --- | --- |
| Existing capability/action/reason catalogs | Already centralized; distinct meanings remain distinct even when text matches |
| Audit field definitions and catalog labels | Owning schema/display definitions; retain persisted field casing |
| Typed resource base names and diagnostic messages | Owning definitions; no Domain dependency on localization |
| Route templates, database table/column/constraint names and provider SQL | Boundary definitions; no generic route/SQL abstraction introduced |
| Formatting tokens, delimiters, framework metadata and configuration keys | Local protocol/adapter definitions or existing framework/options constants |
| Numeric algorithm values and unrelated operational defaults | Not shared semantic validation limits; retain locally |
| Historical migrations, snapshots and independent test expectations | Intentionally frozen/excluded |

## Commands and results

Baseline `dotnet build BHMS_Backend.slnx -c Release --no-restore` passed with zero warnings/errors.
Baseline infrastructure-free tests passed: Domain 48, Application 386, Infrastructure 69, Web 98.

Final Release solution build passed with zero warnings/errors. The final Web test-project build
also passed after extending the guard's named-argument cases. All six suites passed against
Release outputs; the table uses the final Web rerun after the guard-only update. Tests used `dotnet test tests/<suite> -c Release --no-restore --no-build`:

| Suite | Passed | Evidence boundary |
| --- | ---: | --- |
| Domain.UnitTests | 68 | Pure invariants and canonical mappings |
| Application.UnitTests | 395 | Validation, policies and application behavior |
| Infrastructure.UnitTests | 69 | Adapter translation and configuration |
| Web.FunctionalTests | 118 | In-process HTTP/OpenAPI plus source architecture guards |
| Application.FunctionalTests | 353 | Real PostgreSQL application workflows |
| Infrastructure.IntegrationTests | 22 | Real PostgreSQL adapters, constraints and migrations |

The two explicit Audit volume benchmarks were not executed; no benchmark acceptance is claimed.
The final Web suite includes 20 architecture-guard cases. A newly added named-property argument
case initially exposed a missing guard match; the corrected guard passed the full Web rerun.

`dotnet csharpier check .` passed for 469 files. The documented IDE0011 verification command
passed. `pwsh -File scripts/Test-Documentation.ps1` passed with zero errors/warnings, and
`pwsh -File scripts/Test-Documentation.Tests.ps1` passed all 25 fixtures. `git diff --check` passed.

Both PostgreSQL migration suites exercise `Database.HasPendingModelChanges()` and passed,
including fresh/upgrade/idempotent migration scenarios. The standalone
`dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build`
command was not run because no private design-time connection was configured; no fallback
credential was supplied. EF model-drift acceptance is supported by the real migration tests.

Ignored logs use the `artifacts/centralization-` prefix. The baseline commit was `1482511` with
pre-existing uncommitted work; `centralization-incremental.diff` separates changes from that
captured source baseline. Migration/snapshot contents and Git staging were preserved.

## Acceptance and limitations

Parser guards cover registered direct syntax contexts, not arbitrary indirect data flow.
No production analyzer, code generator, dedicated identifier wrapper, translation, frontend,
benchmark, CI execution or deployment is included.
