# API Problem Details contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-03 (request localization and owned HTTP titles) |

API errors use the established RFC 9457-style Problem Details contract. HTTP mapping belongs to
Web; Application expresses semantic outcomes independently of ASP.NET Core.

## Stable response fields

Error responses include HTTP status, `Content-Type: application/problem+json`, `type`, `title`,
`status`, stable machine-readable `code`, and correlation `traceId`.

Optional fields are `errors` for field validation and deliberately safe `detail` for
missing/conflicting resources. Generic errors retain optional `currentVersion` serialization for
compatibility; current production mutations never supply it. Unexpected exception,
provider, database, credential, and stack details are never copied into the body.

Clients branch on status/code rather than English title/detail wording.
Public codes, HTTP status, response fields, and internal audit reason codes are language-invariant.
Display messages follow `Accept-Language`: supported UI languages are `en` and `vi`, with English
fallback and parent matching for regional variants. Invalid/unsupported preferences do not reject
the request. Request data culture stays invariant. `Content-Language` identifies the selected UI
language, including on handled exception responses. Error responses merge `Vary: Accept-Language`
and `Cache-Control: no-store`. Codes, field keys, authorization, and audit outcomes do not change.
See [backend localization](../architecture/backend-localization.md) for bounds and negotiation rules.

Generic titles now use BHMS resource wording consistently instead of framework-title precedence.
Explicit login copy remains explicit. Service-written errors use a safe localized plaintext title
when the JSON writer declines content negotiation; typed Problem results retain their framework
JSON fallback. No raw provider/exception text is added. Existing type URI and code behavior remains
unchanged, including the `http_error` code for 429 and other fallback HTTP statuses. Every endpoint
can return 429 with a `Retry-After` header in whole seconds once a rate limit is reached; the
[rate limiting design](../architecture/rate-limiting.md) lists the limits.

## Error taxonomy

| HTTP | code | Meaning |
| ---: | --- | --- |
| 400 | validation_failed | Invalid input, with field errors where applicable |
| 401 | authentication_required | Missing or invalid current credentials |
| 403 | forbidden | Insufficient capability or required scope |
| 404 | resource_not_found | Missing or intentionally hidden resource |
| 409 | duplicate_resource | Duplicate business key |
| 409 | lifecycle_conflict | Invalid state transition or protected lifecycle invariant |
| 409 | concurrency_conflict | Stale/concurrent mutation; no currentVersion in mutation responses |
| 500 | unexpected_error | Unexpected failure with a generic safe body |

## Create idempotency

[DEC-080](../../../BHMS_Specifications/00-foundation/decision-log.md) adds an optional
`Idempotency-Key` header to these creates: `POST /api/v1/users`, `POST /api/v1/properties`,
`POST .../buildings`, `POST .../floors`, `POST .../rooms` and
`POST /api/v1/properties/{propertyId}/roles`. Without the header, behavior is unchanged.

- Send a new random key (1–128 visible ASCII characters, such as a UUID) per user intent, and
  resend the same key and body when the outcome is unknown.
- Same key and body after success: the original status, `Location` and body are returned for
  30 days, after current authority is rechecked. Nothing is created again.
- Same key with a different body or route: 409 `concurrency_conflict`.
- Same key while the first request is still finishing: 409 `concurrency_conflict`; retry later.
  If the create committed but its response could not be stored, after one minute the key returns
  409 `lifecycle_conflict`: the resource exists, so reload instead of retrying.
- Same key after the 30-day receipt has expired: 409 `lifecycle_conflict`. Reload the resource
  list to reconcile; the create never runs again.
- A failed or rejected attempt stores no result, so the same key and body may be retried.
- An invalid key returns 400 `validation_failed` on the `Idempotency-Key` field.

Keys are scoped to the signed-in user. The server keeps only digests of the key and request.

## Application and Web usage

All Application MediatR use cases and appropriate direct Access/Identity boundaries return
`Result`/`Result<T>`. `ApplicationErrors` constructs shared error categories; module factories retain
business messages and explicit audit defaults. Standard Designer-generated properties read `.resx` resources and satellites using
`CurrentUICulture`; Web owns generic HTTP and login messages, while Application modules own their
messages. Composite templates use `MessageText.Format` with invariant formatting at the consumer.
Resource keys and raw formatting arguments are never serialized as metadata. Standard resource lookup
semantics apply: missing keys return null, empty strings pass through, and missing manifests can
throw. Unexpected exceptions retain the safe generic 500 boundary. See the
[message authoring guidance](../architecture/result-handling.md#resource-backed-messages).
Shared construction does not infer audit reasons. There is no exception-to-Result bridge, legacy Result helper, or business-exception
compatibility handler.

Web checks `IsFailure` and calls `result.Error.ToHttpResult()`; successful DTOs map to Web-owned
Response records. The Result and its internal denial metadata are never serialized.
Authorization precedes validation in the typed pipeline. Preserve established field casing,
including Audit query validator keys, lower-case `cursor`, and Access's camel-case paging keys.

```csharp
return Result<PropertyDto>.Failure(ApplicationErrors.Concurrency());
```

All mutation conflicts omit `currentVersion` and do not perform version recovery reads after
rollback. Client input revisions and successful response versions remain required. The optional
error property and generic serializer remain supported for compatibility; it is not populated
by current production mutation paths. Any future supplied version requires authorized disclosure.
On `409 concurrency_conflict`, clients reload the resource and required access/revision context,
reconcile the user's intended change, and deliberately resubmit with
the refreshed revision. Do not automatically replay a write or infer the new version from the error.
A reload may return 403/404 if authority or visibility changed. This backend phase documents client
expectations; it does not change or verify frontend behavior.

Recognized EF/Identity concurrency and exhausted serialization/deadlock failures map to a neutral
concurrency conflict without a denied audit. Only serialization/deadlock failures retry: Properties
have one attempt, Users/Access have three total attempts. Explicit stale revisions and named duplicate keys
produce one minimized denial after rollback. Unknown provider errors and cancellation remain exceptional. Centralized exception handling
retains safe unexpected errors and framework authentication behavior; bearer challenge/forbid and
status-code middleware retain their own boundaries.

Framework request-binding exceptions with status 400 return safe `validation_failed` Problem
Details, including malformed JSON, omitted required JSON members and members the request does not
declare. Every non-nullable request member is required; a nullable member may be omitted and then
means null. Unknown members are rejected for every request body by one JSON option, so a
misspelled optional member can never be dropped silently. Exception messages and
submitted values are never included. Other binding failures keep their own 4xx status (for example
413 for an oversized body). Only the Web's own `AuthenticationRequiredException` maps to 401; any
other exception, including an `UnauthorizedAccessException` from infrastructure, keeps the generic
500 contract. Unexpected exceptions are logged by type and trace id only (event 5000), never with
their message or stack. A 409 without an Application code uses the generic `http_error` code.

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
