# Checkpoint 3.1 traceability: Tenant create, search and detail

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); MG-02 and DEC-075–079, DEC-082 in BHMS_Specifications; [Tenant contract](../../integration/tenants/tenant-contract.md) |
| Last reviewed | 2026-11-16 (implemented and verified locally; PR and CI not run) |

Scope follows the [Stage 3 plan](../plans/stage-3-implementation-plan.md) section 2. Update,
deactivate/reactivate, Owner-mediated linking, attachments and Contract/Occupancy are not built.

## Acceptance

| Requirement | Implementation | Test evidence |
| --- | --- | --- |
| AC-MG02-001 minimal create, accent-free search | `CreateTenantCommand`, `SearchTenantsQuery`, `TenantText.NormalizeName` | `TenantProfileTests.MinimalTenantShouldBeCreatedActiveAndFoundByAccentFreeName` |
| AC-MG02-007 hidden duplicate, no hint | Unique index `UX_Tenants_IdentityDocumentNormalizedNumber`, `TenantErrors.DuplicateDocument` | `TenantProfileTests.HiddenDuplicateDocumentShouldBeRejectedWithoutAHint`; `TenantPersistenceTests` (inactive included) |
| AC-MG02-009 sensitive write/search rejected, hidden keys absent | `IConditionalPropertyCapabilities` in `AuthorizationBehaviour`; `SensitiveFieldJsonModifier` | `TenantProfileTests.SensitiveWritesAndDocumentSearchShouldBeRejectedAndReadsShouldOmitHiddenKeys`; `TenantContractTests.SensitiveMembersShouldBeAbsentNotNullWithoutPermission` |
| AC-MG02-010 replay and concurrent replay create once; audit failure rolls back | Required `Idempotency-Key` via `WithIdempotency(..., required: true)`; `MutationExecutor` | `TenantReplayAndLimitTests.SameKeyAndBodyShouldCreateOnceEvenWhenSentConcurrently`, `AuditFailureShouldRollBackTheTenantAndItsLink` |
| AC-MG02-012 field rules, code points, today in Asia/Ho_Chi_Minh | `CreateTenantCommandValidator`, `Tenant`, `BusinessCalendar` | `TenantProfileTests.FieldRulesShouldBehaveConsistently`; Domain `TenantTests` (UTC midnight boundary) |
| AC-MG02-013 only an active link at the route Property reads | `TenantReadAccess.Readable` | `TenantProfileTests.OnlyAnActiveLinkAtTheRoutePropertyShouldGrantReads` |
| AC-MG02-014 expired or revoked replay never re-creates | Shared idempotency store | `TenantReplayAndLimitTests.ExpiredOrRevokedReplayShouldNeverCreateAgain` |
| Scope before filter, count and paging | `TenantReadAccess` applied first | `TenantProfileTests.ScopeShouldApplyBeforeFiltersCountAndPaging` |
| Anti-enumeration rate limits (DEC-082) | `TenantRateLimitPolicy` (in memory per instance) | `TenantReplayAndLimitTests.CreateAndDocumentSearchShouldBeLimitedPerUser` |
| Criteria never logged | Search is POST with a body; no body logging | `TenantReplayAndLimitTests.SearchCriteriaShouldNeverReachLogs` (log level Trace) |
| Audit without personal values | `TenantAuditDefinitions` (HasIdentityDocument only) | `TenantProfileTests.FullProfileShouldRoundTripWithoutPersonalValuesInAuditOrReceipt` |
| Migration `AddTenants` | `TenantConfiguration`, `TenantPropertyLinkConfiguration` | `TenantPersistenceTests.AddTenantsMigrationShouldApplyRevertAndReapplyOnARoomDatabase` |

## Contract changes made during implementation

Committed before the code that relies on them (`docs(tenants): align duplicate and binding errors
with shared rules`):

- `409 duplicate_resource` has no `errors` map, like every other duplicate response.
- Binding errors (malformed JSON, wrong type, unknown member) and a missing `Idempotency-Key`
  return `400 validation_failed` before authorization, as on every other route.

## Evidence — 2026-11-16

Run locally on Windows with Docker Desktop (PostgreSQL through Aspire), branch
`claude/happy-gauss-034094`.

- `dotnet build BHMS_Backend.slnx -c Release`: 0 warnings, 0 errors.
- `dotnet csharpier check .`: clean.
- `powershell -NoProfile -File scripts/Test-MessageResources.ps1`: passed (8 catalogs, 7 vi).
- Focused runs: Domain `Tenants` 38 passed; Infrastructure.IntegrationTests `Tenant` 2 passed;
  Application.FunctionalTests `Tenants` 13 passed; Web.FunctionalTests `TenantContract` 6 passed;
  Application.UnitTests 461 passed.
- Full suite `dotnet test BHMS_Backend.slnx -c Release --no-build`: 1,298 passed, 0 failed across six projects (Domain.UnitTests 112, Infrastructure.UnitTests 76,
  Application.UnitTests 461, Infrastructure.IntegrationTests 38, Web.FunctionalTests 214,
  Application.FunctionalTests 397).

## Not verified

- CI has not run; no PR is open.
- `scripts/Test-Documentation.ps1` needs PowerShell 7 (`pwsh`), which is not installed here; links were checked by hand.
- Telemetry exporters were not inspected; the log test covers logging providers only.
- Rate limits hold for a single instance only (DEC-082).
- No live frontend run against this backend yet.
