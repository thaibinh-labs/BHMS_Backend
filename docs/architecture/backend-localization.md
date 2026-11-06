# Backend localization

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Web / Application messages / Identity adapters |
| Authority | [Repository instructions](../../AGENTS.md); [API error contract](../integration/api-error-contract.md) |
| Last reviewed | 2026-11-03 (implementation; execution results in the linked evidence) |

## Ownership and request flow

Web selects `en` or `vi` from `Accept-Language`, using request-localization middleware.
Request `CurrentCulture` is invariant; `CurrentUICulture` selects display resources.
Application validators and error factories continue reading strongly typed resources at the
point of use. Infrastructure's Identity describer translates password descriptions. Web owns
generic HTTP titles, status-page presentation, and the explicit login rejection.

Domain, authorization, transactions, persistence, JSON types, canonical values, field paths,
audit semantics, and user-authored data are unchanged. The client owns UI and locale formatting.
No language is persisted in the database and no localization service/library is added.

## Language selection

The only provider is
[`AcceptLanguageUiCultureProvider`](../../src/Web/Infrastructure/Localization/AcceptLanguageUiCultureProvider.cs),
a bounded subclass of the framework header provider. It uses the framework strict list parser,
rejects invalid basic language ranges and HTTP quality syntax, excludes `q=0` and wildcards, and stably orders positive
preferences by descending quality. Omitted quality is 1. Supported matching is case-insensitive;
parent fallback maps `vi-VN` to `vi` and `en-US` to `en`.

The combined physical header values are limited to 4,096 characters and 16 ranges. Missing,
empty, malformed, oversized, unsupported-only, and wholly excluded preferences fall back to
English without 400/406. If any list item has invalid quality syntax, the whole header falls
back. Wildcards do not select a concrete language. Equal qualities retain input order.
Cookies, query strings, and route values cannot override the header.

This is preference selection, not strict representation rejection: when no supported positive
preference remains, English is returned even if all supported languages were excluded.
Raw headers are not logged by the provider or rewritten. No user-specific lookup is performed.

## Pipeline and response metadata

`UseRequestLocalization` precedes header finalization registration, exception handling,
localized status pages, and the existing routing/CORS/limiter/authentication/authorization pipeline.
The final `OnStarting` callback reads `IRequestCultureFeature` and restores `Content-Language`
after exception handling clears response headers. It merges `Vary: Accept-Language` and
`Cache-Control: no-store` for 400-599 responses, preserving other values and challenge headers.
Successful data responses do not gain language-dependent query or cache identities.

Generic Problem Details titles are deliberately set from BHMS resources before framework
writers fill defaults. Explicit login titles/details remain explicit. Existing status codes,
public codes, type URI behavior, trace IDs, and optional compatibility fields remain intact.
Service-written errors fall back to a safe UTF-8 plaintext title when the JSON writer declines;
typed Problem results retain their framework JSON fallback. HEAD/status-page and already-started
response handling must not introduce a body or overwrite an existing response.

Transport failures rejected before this middleware, HTTP protocol reason phrases, operational
health payloads, OpenAPI descriptions, and diagnostics are not translated application copy.

## Resource authoring and fallback

Neutral `.resx` files remain the English source. Complete `.vi.resx` satellites exist for:
Common, Properties, Users, Access, Audit errors, and Web HTTP errors. No duplicate `.en.resx`
or per-language Designer classes are needed. Standard ResourceManager fallback remains unchanged;
build tests require exact Vietnamese coverage so fallback does not hide missing translations.

[`AuditDisplayMessages`](../../src/Application/Audit/Messages/AuditDisplayMessages.resx) remains
neutral English. `AuditContractCatalog` builds fallback labels once as a singleton. Clients
translate known codes, then use the neutral label or original code. Recorded values, custom
names, business reasons, capability keys, resource names, and identifiers are never translated.

Preserve composite argument indices and format specifiers such as `{0:D}`. Use `MessageText.Format`
for Application composite templates; it remains invariant. Validation text must not interpolate
submitted values. Keep callbacks deferred, predicates/cascade/order/field overrides unchanged,
and distinct messages distinct where the existing pipeline deduplicates strings.

Never set generated static resource `Culture` properties, process-wide culture defaults,
or cache resolved messages. Keep the standard generator workflow described in
[result handling](result-handling.md#resource-backed-messages). For this increment, the existing
Microsoft `StronglyTypedResourceBuilder` and C# CodeDOM provider generated the three updated
neutral Designers; no generator code or runtime dependency was added to the repository.

## Identity and diagnostics

The registered `LocalizedIdentityErrorDescriber` overrides seven password descriptions while
preserving base error codes and policy. UserManager/PasswordValidator continue owning password
validation. The outcome translator retains duplicate/concurrency precedence, current-password
field routing, and audit classification. Only known password descriptions pass through;
unknown provider descriptions use a safe localized generic value.

Startup setup failures include code-owned operation text and ordered Identity codes, never
localized descriptions. Structured log templates and persisted audit values remain invariant.

## Verification and deployment

See [testing strategy](../development/testing-strategy.md) and
[localization verification](../evidence/localization/backend-localization-verification.md).
Resource tests check exact satellites, accessor coverage, and composite templates; HTTP tests
send actual headers and overlap languages across awaits. PostgreSQL tests cover numeric data,
account operations, rollback/rejections, and cross-language Audit cursors.

Publish both Application and Web Vietnamese satellite assemblies. The deployment runtime must
support `en` and `vi`; do not enable invariant-globalization mode that prevents named UI cultures.
Deploy this backend before a frontend release that relies on translated server validation.
No application database migration or reset is part of localization deployment.
