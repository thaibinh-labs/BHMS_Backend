# Pagination implementation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

Extracted from the original checkpoint record. Outcomes and limitations are historical; no tests were rerun during documentation migration.

## Implementation verification — 2026-10-16, before AutoMapper adoption

The five existing page-number endpoints have adopted the shared component. Release build completed with zero warnings/errors. Verification used the existing test infrastructure, including real PostgreSQL via Aspire/Docker:

| Check | Result |
| --- | --- |
| Application unit suite | 191 passed |
| Infrastructure unit suite, including protected Audit cursors | 21 passed |
| Web functional suite | 27 passed |
| Selected Application functional tests: Properties/hierarchy, account management, capability authorization, and Audit reads | 89 passed |
| PostgreSQL Audit seek SQL regression | 1 passed |

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter "FullyQualifiedName~.Properties.|FullyQualifiedName~.UserAccountTests|FullyQualifiedName~.CapabilityAuthorizationTests|FullyQualifiedName~.Infrastructure.AuditReadTests"
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build --filter FullyQualifiedName~AuditQueriesShouldSeekInPostgresWithoutJsonCountsOrOffsets
```

`PageRequestTests` covers invalid inputs before provider execution, valid/overflowing offset boundaries, cancellation, and shared-rule composition. `PaginationContractTests` exercises all five real endpoints for authorized/filtered totals, ordering, item fields, defaults, empty/beyond-last pages, large valid offsets, and field-specific validation errors. OpenAPI checks cover the five shared responses and the two unchanged Audit cursor responses. The Audit SQL regression confirms keyset traversal still uses bounded queries without counts or offsets.

These results establish functional behavior and query translation, not production-scale performance or a consistent read snapshot. No migrations, frontend changes, or generated-client regeneration were performed.

## AutoMapper projection verification — AM-3, 2026-10-16

The Application lists/details now use the registered profiles. The expression-based pagination
overload remains in use for Users/Property members. Both overloads share the same validation,
count, and offset implementation. The AM-3 [checklist execution record](../../archive/plans/automapper-implementation-plan.md)
contains the commands and scope boundaries.

| Check | Result |
| --- | --- |
| Release build | 0 warnings, 0 errors |
| Application unit suite | 213 passed; both paging overloads reject invalid/overflow inputs and modified requests before I/O, and honor cancellation |
| Infrastructure unit suite | 21 passed |
| Web functional suite | 38 passed |
| Selected PostgreSQL functional tests | 89 passed: Properties/hierarchy/pagination, account workflows, capability authorization, and 7 new projection cases |

The new PostgreSQL cases compare all five Application projections with runtime mappings for
active/inactive status, optional field clearing, authoritative hierarchy IDs, and stored versions.
Three generated hierarchy page queries are inspected and executed with WHERE, ORDER BY,
LIMIT/OFFSET, no relationship joins or audit metadata columns, and no entity tracking. Existing
endpoint tests still verify scoped totals, ordering, fields, empty pages, valid large offsets,
validation errors, and OpenAPI. This is provider/contract evidence, not a scale benchmark.

### Paged query base follow-up — 2026-10-16

Properties, Buildings, and Floors now inherit their pagination properties and MediatR response contract from `PagedQuery<TItem>`. All constructor callers use object initializers for paging. This follow-up preserves the existing HTTP contracts, query validators, helper validation, standalone access-service `PageRequest`, and Audit cursor implementation.

Verification: Release build passed with zero warnings/errors; all 195 Application unit tests and 50 selected PostgreSQL Application functional tests passed. The unit suite includes inherited defaults and rejection of invalid query copies created after initial validation. The functional selection includes all five pagination endpoint contracts, hierarchy/Property authorization, and OpenAPI checks.

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter "FullyQualifiedName~.Properties."
```
