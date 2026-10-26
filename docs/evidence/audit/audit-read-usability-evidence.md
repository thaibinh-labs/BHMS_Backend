# Audit read usability implementation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Audit / Application metadata, Infrastructure reads, and Web contracts |
| Authority | [Completed minimal implementation plan](../../archive/plans/audit-read-usability-plan.md); [Audit API contract](../../integration/audit/audit-read-api-contract.md); current source and executed checks |
| Last reviewed | 2026-10-24 (C0-C4 backend acceptance complete; fresh Release build and 973 affected-suite tests passed) |

## Baseline and scope

Executed on 2026-10-24 from baseline commit
`b6f765ff4278e1f4831a26701b8ecde403fd5fd6`. Initial worktree changes were only the earlier
`docs/README.md` edit and untracked minimal plan. Those documentation changes were retained;
no commit or staging operation was performed.

The approved increment has exactly one new public summary member, nullable `actorDisplayName`,
and readable English action/resource labels in existing metadata. The field is included in list
items and detail's `event`. All raw event/change fields, actor access snapshots, metadata codes/
ordering/collections, requests/routes, persistence, and permission rules remain unchanged.
The `/actors` directory implementation and contract are unchanged.

Environment: Windows, .NET SDK 10.0.400, pinned CSharpier 1.3.0, Microsoft .NET Framework ResGen,
and Docker Desktop engine 29.6.2. Docker was initially stopped and was started for the documented
Aspire/PostgreSQL test environment. No application credentials, live frontend accounts, or production
database were used.

Initial focused runs passed 168 Application Audit/resource tests and 29 Web Audit/mapping tests.
The Web baseline used existing Release outputs; these initial observations are not a replacement
for the fresh solution build and complete affected-suite results below.

## Contract and source review

| Area | Verified implementation intent |
| --- | --- |
| Event summary | One nullable name; current at read time; original IDs and all pre-existing evidence remain |
| Event detail | Same summary member; historical `actor`, raw changes, reasons and redaction remain independent |
| Metadata | Four existing collections; 27 action labels and six resource labels use neutral English resources; outcome/actor-kind wording and code ordering preserved |
| Name eligibility | Already-scoped User actors, including inactive actors and unknown historical events; no administration/current membership requirement |
| Name fallback | Null for System/unsupported actors, missing actors/IDs and blank names; no username/email fallback |
| Query behavior | Existing event query plus at most one deduplicated ID/display-name projection; only first `limit` rows supply lookup IDs |
| Consistency | Existing post-read access-version recheck remains after lookup; no new snapshot guarantee |
| Scope exclusion | No typed values, reference resolver, additional metadata collection, producer/persistence change, migration, or frontend implementation |

The simple label switch uses existing constants and resource accessors; unknown codes fall back
unchanged. Discovery-based tests cover current registered action/resource catalogs without freezing
an operation count. Standard Designer output was generated using the installed ResGen path recorded
in [resource generation evidence](../error-messages/standard-resx-designer-migration.md).
The new catalog has 33 entries. Resource source-reader/writer validation covers 111 values in
seven catalogs, including the existing six catalogs.

## Commands and results

All final test suites use outputs of the fresh Release solution build and run sequentially.
Tests at different boundaries prove different properties.

| Command | Current result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | Passed: 394, failed: 0, skipped: 0 |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | Passed: 121, failed: 0, skipped: 0 |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | Passed: 69, failed: 0, skipped: 0 |
| `dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build` | Passed: 34, failed: 0, skipped: 0; 2 explicit large-volume benchmarks not selected |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | Final rerun passed: 355, failed: 0, skipped: 0 |
| `powershell -NoProfile -File scripts/Test-MessageResources.ps1` | Passed: source-reader/writer round-trip for 111 values in 7 catalogs |
| `dotnet csharpier check .` | Passed: 465 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed: 88 pages, 702 local targets, 0 errors, 0 warnings after final archive/link updates |
| `pwsh -File scripts/Test-Documentation.Tests.ps1` | Passed: 25 validator fixtures, each checking read-only behavior |
| `git diff --check` and new-source whitespace review | Passed; standard generated Designer layout preserved |

## Acceptance scenarios and limits

- Application tests check readable English under `en` and `vi-VN`, current catalog coverage,
  stable option ordering/codes, unchanged outcome/actor-kind labels, and unknown-code fallback.
- Web tests check exactly the existing summary members plus the nullable name, detail propagation,
  nullable-string OpenAPI schema, unchanged change/metadata shapes, masking, and tolerant legacy
  subset deserialization. This is not certification for arbitrary strict external clients.
- PostgreSQL adapter tests passed checks for page limits 1/50/100, deduplicated actor IDs,
  excluded lookahead/out-of-scope actors, minimal projections, inactive/blank/missing/System/
  unsupported actors, rename without event mutation, empty pages, and failure/cancellation propagation.
- PostgreSQL application tests passed actual list/detail HTTP responses, existing Property scope/
  directory/redaction coverage, and a reader access-version update injected during the new User query.
  Both injected list/detail races passed: data materialized during stale authority was withheld.
- No benchmark, production scale/SLA, frontend integration, deployment, translated backend, or
  historical-name snapshot acceptance is claimed. Domain source is unchanged; its suite was not
  required for this read-side increment.

### Projection test adjustment

The initial application suite found one existing assertion using `capture.Commands.Single()`
for an event page. The new bounded name lookup intentionally adds a second command. Updated
`InfrastructureProjectionTests` to require exactly two commands and select the event/name SQL
by table, preserving the existing event-column/order/limit checks and adding name-column privacy
checks. The remaining 354 tests, including both name-read access-revision races, passed in that
initial run. The subsequent Release build passed with zero warnings/errors, all 121 Web tests
(including stronger original-field comparisons) passed again, and all 355 application workflow
tests passed. No production change was needed to correct this test assumption. Unchanged
Application/Infrastructure unit and adapter test results above came from the preceding fresh build;
only test assertions changed before the final rebuild/reruns.

## Completion

All 35 C0-C4 checklist items are complete. The plan was moved to `docs/archive/plans/` following
the documentation lifecycle. Final diff review confirmed no Domain/model/migration changes,
new endpoints, request/metadata collections, typed values, reference-resolver services, writer
changes, or frontend edits. The Git staging index was left untouched and all earlier documentation work
was preserved. Backend acceptance covers 973 passing selected tests; the two explicit volume
benchmarks are excluded. No arbitrary strict-client, frontend, deployment, or capacity acceptance
is inferred from these results.

## Release and rollback boundary

Existing response members remain usable. English label wording can be visible to the current
frontend immediately; consuming `actorDisplayName` and providing Vietnamese labels require its
separate frontend plan. Clients targeting older backend deployments must allow the new member to
be absent. Rolling back removes read enrichment/restores label wording without a database rollback
or event rewrite. Missing-name nulls are not evidence of deletion or current domain access.
