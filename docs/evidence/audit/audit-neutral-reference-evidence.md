# Neutral Audit references and frontend presentation verification

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Access / Audit reads and frontend Audit presentation |
| Authority | User-approved neutral values/context design; [read contract](../../integration/audit/audit-read-api-contract.md#neutral-detail-references-and-access-values); MG-06 visibility and atomicity rules |
| Last reviewed | 2026-10-28 (local checks executed; no deployed acceptance) |

## Execution context

Executed locally on 2026-10-28 against backend baseline `52859ef`. The backend checkout was clean
and returned original masked values; the earlier localized formatter was absent. The frontend had
unrelated staged Access/User changes. This implementation leaves that index unchanged and adds
only unstaged Audit changes. Environment: Windows, .NET SDK 10.0.400, Docker Engine 29.6.2,
PostgreSQL through existing Aspire fixtures, Yarn Classic 1.22.22 and Chromium through Playwright.

Backend adds detail-level references after masking, using current directory gates and contextual
identity queries before the final reader revision check. Original Before/After values, shared
projector, producers, validators, persistence, transactions, identity SQL and database model remain
unchanged. No backend Vietnamese presentation resource was added. The frontend decodes supported
values into Vietnamese text in the existing table using the approved Access presentation interface.

See the [frontend contract](../../../../BHMS_Frontend/docs/integration/audit-neutral-references.md)
and [frontend evidence](../../../../BHMS_Frontend/docs/evidence/audit-neutral-reference-verification.md).

## Backend commands and results

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 442 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 121 passed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | 360 passed with real PostgreSQL |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter "FullyQualifiedName~AccessAuditReferenceTests\|FullyQualifiedName~AuditActorNameRaceTests"` | 7 passed; also covered by final full functional run |
| `dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build --filter "Name~IdentityBatchesShould\|Name~AuditQueriesShould\|Name~ActorNamesShould\|Name~UnusableActorNames\|Name~EmptyAndUnidentified\|Name~ActorNameLookupFailures"` | 14 passed with real PostgreSQL |
| `dotnet csharpier check .` | Passed |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed |
| `git diff --check` | Passed |

Literal `|` alternatives in filters are escaped only for the Markdown table. Database results are
actual test-body execution, not provider mocks or setup-only success.

## Acceptance evidence

- Unit tests cover extraction from both sides, deduplicated contextual IDs, null/empty collections,
  unsupported or masked fields, malformed-field atomic fallback, unknown capability tokens,
  name-discovery capability gates, ID-only references, and overbroad store-result rejection.
- One reference batch and three needed scope checks are asserted for both 1 and 100 assignments.
  A real PostgreSQL interceptor counts two identity reads (Property and Role) across both sides of
  a two-assignment event. No per-assignment query was introduced.
- HTTP tests compare every returned change value to stored `ChangesJson` and check the unchanged
  four-member change object plus neutral reference output. The full suite retains existing producer
  encoding, audit rollback, append-only, authorization and transaction tests.
- Current renamed/inactive Property/Role labels resolve without rewriting values. Cross-Property,
  protected and missing Role names remain null. Revoking administration masks values and removes
  their references. Reset staff references resolve inactive users by DisplayName only.
- Both mocked and real database race tests change reader revision during the new reference lookup
  and withhold the response. Lookup faults and cancellation propagate.
- The frontend passes 157 focused Audit/API/cache/mock/workflow tests, 41 boundary checks and two
  Chromium cases at 375px/1440px. The new mock masking test removes references with hidden values.
  Production build/artifact checks and type checks pass; lint has 0 errors and 80 warnings in other
  existing browser/tooling files.

## Limits and rollout

References contain current labels, not historical snapshots; they do not reconstruct effective
access. Encodings are now documented client contracts with matching backend/frontend parser cases.
Missing reference metadata yields ID-only UI, and malformed or prior prose values retain raw
fallback. Entity names are business data and are not translated. Backend messages remain English;
the frontend owns Vietnamese system labels and capability descriptions.

No migration, backfill, writer change, broad framework, additional directory endpoint or client
administration request was introduced. Both artifacts are uncommitted and undeployed. Frontend
browser checks use synthetic MSW responses and fallback fonts; they do not establish authenticated
live-backend, production or physical-device acceptance. Large-volume benchmarks were not rerun.
