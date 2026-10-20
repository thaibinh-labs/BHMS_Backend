# API Problem Details contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Web / API error contracts |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-20 (error factory guidance/source review; verification reported separately) |

API errors use the established RFC 9457-style Problem Details contract. HTTP mapping belongs to
Web; Application expresses semantic outcomes independently of ASP.NET Core.

## Stable response fields

Error responses include HTTP status, `Content-Type: application/problem+json`, `type`, `title`,
`status`, stable machine-readable `code`, and correlation `traceId`.

Optional fields are `errors` for field validation, `currentVersion` after authorized concurrency
resolution, and deliberately safe `detail` for missing/conflicting resources. Unexpected exception,
provider, database, credential, and stack details are never copied into the body.

Clients branch on status/code rather than English title/detail wording.

## Error taxonomy

| HTTP | code | Meaning |
| ---: | --- | --- |
| 400 | validation_failed | Invalid input, with field errors where applicable |
| 401 | authentication_required | Missing or invalid current credentials |
| 403 | forbidden | Insufficient capability or required scope |
| 404 | resource_not_found | Missing or intentionally hidden resource |
| 409 | duplicate_resource | Duplicate business key |
| 409 | lifecycle_conflict | Invalid state transition or protected lifecycle invariant |
| 409 | concurrency_conflict | Stale/concurrent mutation; optional safe currentVersion |
| 500 | unexpected_error | Unexpected failure with a generic safe body |

## Application and Web usage

All Application MediatR use cases and appropriate direct Access/Identity boundaries return
`Result`/`Result<T>`. `ApplicationErrors` constructs shared error categories; module factories retain
business messages, audit defaults, and version formatting. Shared construction does not infer audit
reasons. There is no exception-to-Result bridge, legacy Result helper, or business-exception
compatibility handler.

Web checks `IsFailure` and calls `result.Error.ToHttpResult()`; successful DTOs map to Web-owned
Response records. The Result and its internal denial metadata are never serialized.
Authorization precedes validation in the typed pipeline. Preserve established field casing,
including Audit query validator keys, lower-case `cursor`, and Access's camel-case paging keys.

```csharp
return Result<PropertyDto>.Failure(new ApplicationError(
    ApplicationErrorKind.Concurrency,
    "The resource changed after it was loaded.",
    currentVersion: authorizedVersion));
```

A current version may be omitted. Resolve and authorize its disclosure before constructing the
error. Raw provider errors and cancellation remain exceptional. Centralized exception handling
retains safe unexpected errors and framework authentication behavior; bearer challenge/forbid and
status-code middleware retain their own boundaries.

Duplicate roles use Duplicate, last-Owner and
protected Owner state guards use Lifecycle, and explicit stale revisions use Concurrency.
Malformed authorized input has no denied event. Authority violations remain 403; unknown/Owner-only
operational keys and invalid assignment relationships remain 400 with explicit business reasons.
Audit reasons are internal and searchable without rewriting history.

Audit authorization, invalid cursors, revision checks, and missing/hidden details return typed
outcomes. Masking occurs before Web response mapping, and read rejection adds no denied event.
OpenAPI schema identifiers follow Web contract type names.

## Verification

`Web.FunctionalTests` verifies HTTP statuses, content types, fields, public codes, private metadata
exclusion, unexpected faults, framework authentication, and OpenAPI response contracts without a database.
PostgreSQL suites verify resource visibility, mutations, audit, and actual adapter behavior.

```powershell
dotnet test tests/Web.FunctionalTests --no-restore
```

The [contributor guide](../architecture/result-handling.md) describes ownership, transaction behavior, and extension rules.
