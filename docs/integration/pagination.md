# Pagination conventions

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Application / shared pagination |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-21 (explicit Property context correction; dated verification recorded separately) |

Page-number pagination is the default for BHMS list APIs. Cursor pagination is selected explicitly for use cases that need sequential traversal of large or frequently growing datasets, such as Audit history.

## Shared page-number contract

`Application/Common/Pagination` owns `PagedResult<T>`, `PagedQuery<TItem>`, `IPagedRequest`, `PageRequest`, `PageRequestValidator<T>`, `PaginationDefaults`, and the EF `ToPagedResultAsync` extension. Application already depends on EF Core; Infrastructure adapters reuse this component without a new repository or service layer.

Requests retain the flat `page` and `pageSize` parameters. Defaults are page 1 and size 20; size must be between 1 and 100. Invalid inputs return the existing `400 validation_failed` contract. MediatR validators retain `Page`/`PageSize` field names; access administration retains camel-case `page`/`pageSize`. Invalid access-list sizes now correctly identify `pageSize` rather than `page`.

The response has exactly four fields:

```json
{
  "items": [],
  "totalCount": 0,
  "page": 1,
  "pageSize": 20
}
```

`totalCount` is the count after authorization scope and filters, before paging. Pages beyond the available results return empty items, the filtered total, and the requested page/size. Inputs are rejected rather than clamped. Offset calculation uses `((long)page - 1) * pageSize`; values above `int.MaxValue` are rejected before conversion. Unlike the old `page <= int.MaxValue / pageSize` guard, this accepts every representable offset.

## Query ownership and usage

MediatR page-number queries inherit `PagedQuery<TItem>`. The base record defines init-only `Page` and `PageSize` with the shared defaults, implements `IPagedRequest`, and declares `IRequest<Result<PagedResult<TItem>>>`. Derived records define only their own filters/resource identifiers and retain their authorization attributes and `IPropertyRequest` implementation where applicable:

```csharp
public sealed record GetPropertiesQuery(string? Search = null, string? Status = null)
    : PagedQuery<PropertySummaryDto>;

var request = new GetPropertiesQuery(search, status)
{
    Page = page,
    PageSize = pageSize,
};
```

Endpoints still bind flat `page`/`pageSize` parameters and initialize the inherited properties. C# callers previously supplying paging constructor arguments must use initializers instead. `PageRequest` remains the standalone carrier for non-MediatR callers; cursor queries do not inherit this base.

Inheritance does not attach validation automatically: each query validator explicitly composes `PageRequestValidator<TQuery>`. The helper retains execution-boundary validation because init-only properties can still change through a `with` expression after pipeline validation. Invalid copies are rejected before database execution.

The caller applies authorization, resource relationships, scope, filters, no-tracking, and deterministic ordering with a unique tie-breaker before calling the helper. Never supply an unscoped query and filter the resulting page in memory: both items and totals could disclose unauthorized data.

```csharp
return await query
    .OrderBy(item => item.NormalizedCode)
    .ThenBy(item => item.Id)
    .ToPagedResultAsync(request,
        item => new ItemDto(item.Id, item.Name), cancellationToken);
```

The extension accepts `IOrderedQueryable<TSource>`, `IPagedRequest`, either a projection expression
or `AutoMapper.IConfigurationProvider`, and cancellation. Both overloads share one private core:
snapshot and validate paging values, execute `CountAsync`, apply `Skip`/`Take`, project, and execute
`ToListAsync`. Reads are sequential on the same context. The caller must ensure the ordering is
unique; the ordered-query type alone cannot prove that.

Property, Building, and Floor lists use module-owned AutoMapper profiles. Specify both generic
arguments because the destination type cannot be inferred from the configuration argument:

```csharp
return await query
    .OrderBy(building => building.NormalizedCode)
    .ThenBy(building => building.Id)
    .ToPagedResultAsync<Building, BuildingDto>(request, mapper.ConfigurationProvider, cancellationToken);
```

`ProjectTo<TItem>` runs after entity scope, filtering, ordering, and paging and immediately before
materialization. Detail handlers likewise project after authoritative resource predicates and
before `SingleOrDefaultAsync`. Profiles supply DTO field conversion; authorization remains in
the existing pipeline and query code. The expression overload remains available for policy-derived
projections such as Users/Property members. Neither overload changes the public response contract.

Both helper overloads return `Result<PagedResult<TItem>>`. Execution-time validation produces an
`ApplicationErrorKind.Validation` failure with exact field keys before database execution;
cancellation and provider errors still propagate. Property hierarchy endpoints map successful
pages to Web-owned `PageResponse<TResponse>`. Access now returns
`Result<PagedResult<AccessUserSummaryDto>>` and maps it to the same Web page carrier.
Its obsolete legacy adapter has been removed; camel-case `page`/`pageSize` errors remain unchanged.

Count and item reads do not provide a consistent transaction snapshot. Concurrent changes can affect the results between reads or page requests. Exact counts and deep offsets retain their database cost; the shared helper is not a performance guarantee.

## Page contracts

Properties, Buildings, Floors, Rooms, Users, and Property members use `PageResponse<T>` with
`items`, `totalCount`, `page`, and `pageSize`. OpenAPI uses Web contract type names.

## Cursor pagination

Audit events and actor lookup retain their independent `AuditPage<T>` contract and protected cursors. See [Audit read API contract](audit/audit-read-api-contract.md). Do not route these reads through the count/offset helper or add totals/page numbers to their responses.

Before adopting cursor pagination for another use case, define its deterministic ordering, continuation keys, filters, reader/access binding, token protection, maximum size, and supporting database indexes. Cursor policy belongs to that use case; there is no automatic pagination-mode switch or combined universal response.

## Adoption checklist

- [ ] Confirm the approved API needs page numbers and an exact filtered total.
- [ ] Derive MediatR queries from `PagedQuery<TItem>` and compose `PageRequestValidator<TQuery>` in the use-case validator. Non-MediatR callers use `PageRequest` and validate it after authorization.
- [ ] Apply authorized scope, resource relationships, and filters before the helper; retain no-tracking and unique ordering.
- [ ] Supply a module-owned AutoMapper projection or an explicit expression for policy-derived fields; pass cancellation through.
- [ ] Verify boundaries, scoped/filtered totals, traversal, empty/beyond-last pages, HTTP errors, and OpenAPI contracts. Use real PostgreSQL tests for query translation and database behavior.
- [ ] Review generated-client schema changes and record actual verification evidence separately from assumptions.


## Verification evidence

See the [dated verification record](../evidence/platform/pagination-evidence.md). Historical passes do not establish current acceptance.

Room lists use a module-owned joined projection, with optional Building/Floor left joins, and sort
by normalized Property code, normalized Room code and Room ID. Scope and filters remain in SQL
before count/paging. See the [Room contract](properties/room-contract.md).

Room lists use only `/api/v1/properties/{propertyId}/rooms`. Property authorization precedes
validation; capability-aware scope and the route Property constrain SQL before filtering/counting/
paging. There is no cross-Property Room list route.
