# Contract values and validation ownership

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Backend engineering |
| Authority | [Coding standard](coding-standard.md); current source; approved BHMS specifications |
| Last reviewed | 2026-10-30 (paired Room location predicate; execution evidence recorded separately) |

## Choose the semantic owner

| Meaning | Owner and mechanism |
| --- | --- |
| Shared business canonical value | `Domain.Constants`, grouped by meaning: `StatusValues`, `CurrencyCodes`, `Roles` |
| Module-only business value | Owning Domain module, such as `RoomStatusValues` |
| Business state and transition | Module enum and entity methods, not string comparisons |
| Business limit or pure invariant | Existing entity/value object or Domain helper |
| Explicit validation field path | Application module's `*Fields` catalog |
| Request-only rule or limit | Application module; `BusinessReasonRules`, `AuditReadLimits` |
| Resource label used by shared errors | Application `ResourceNames`; existing module error factories retain policy |
| Audit identity or wire marker | Existing Application audit catalogs/definitions and formatters |
| Message text | Existing typed `.resx` accessor; resource keys remain inside accessors |
| Provider error code or storage-only bound | Infrastructure |
| HTTP/OpenAPI identifier | Web |
| Service/health-check identifier | Shared |

Declare canonical spellings explicitly; renaming a C# member must not rename an API or persisted
value. Reuse `StatusValues.Inactive` in both Property and Room converters without declaring a
second inactive constant. This shares vocabulary, not state machines. Never use role names as a
replacement for capability/resource authorization.

Equal text can have different meanings. `PropertyFields.Code` and `ProblemDetailsKeys.Code` are
separate contracts. Audit resource types and not-found display labels likewise retain separate
owners. Identical numeric values are not sufficient reason to merge limits: Users accepts a
200-character display name while the existing storage bound remains 256.

## Apply values and rules

Use enums inside business logic and canonical converters at string boundaries. A converter's
`TryFromCanonicalValue` rejects unknown/case-mismatched values; callers separately decide whether
null/empty is allowed. Room creation then applies `Room.IsAllowedInitialStatus`; filtering and
historical audit can represent all four Room states.

Use `UserAccountFields.Create.AccessAssignments` in validators, handlers and adapters. Preserve
existing `displayName`, nested paths, Pascal-case inferred names, lower-case cursor/paging keys,
and empty-root overrides. Do not globally change FluentValidation naming or derive paths from
`nameof`. Dynamic framework-produced field names remain supported.

Reuse `TextRules`, `BusinessCode.IsValid`, `Room.IsValidTypeLabel`, `Room.HasPairedLocation`,
and `Room.IsValidArea` where the original checks agree. Domain remains authoritative. Preserve
normalization order, Domain exception parameters, validator count/order/conditions, messages and
grouping. Keep decomposed validators decomposed when multiple failures are observable. Passwords
are never trimmed; Identity owns credential strength and credential verification.

Live EF configuration may interpolate trusted canonical constants, but must emit identical SQL
and model metadata. Run the documented [model checks](../operations/database-migrations.md).
Never rewrite historical migrations or snapshots for constant adoption.

## Version values

| Kind | Type and name | Changes when | Used by |
| --- | --- | --- | --- |
| Business record revision | `uint Version`, mapped to PostgreSQL `xmin` | PostgreSQL writes the row | Property, Building, Floor, Room and every new business module |
| Identity and access stamp | `Guid AccessVersion`, an EF concurrency token | Code changes the user's or role's access | `ApplicationUser`, `ApplicationRole` |
| Format version | `int` | The stored or encoded format changes | Audit cursors, idempotency intents |

Identity rows are also written by ASP.NET Identity for failed sign-ins, lockout and security
stamps, so `xmin` would raise false conflicts there and could not tell clients that access
changed. The role responses name their access stamp `version`; it is kept for compatibility.

## Enforcement and legitimate literals

`ContractValueArchitectureTests` parses all production C# using a test-only Roslyn dependency.
It rejects direct field/resource literals at registered APIs, field-error dictionary keys,
literal status allowlists and duplicate registered canonical values. Missing source fails the
guard instead of silently skipping it. Named arguments, fully qualified calls, multiline syntax,
comments and owner declarations have focused checks.

This is a targeted syntax guard, not a whole-program data-flow analyzer. Indirect strings passed
through variables and new APIs require review and additional registrations. New canonical
vocabulary must have an owner, independent contract assertions and guard coverage. Do not add
blanket path exclusions or an unrestricted legacy baseline.

Literals remain valid at their definition: catalog metadata, audit field names, route declarations,
SQL/column identifiers, provider syntax, formatting tokens, local diagnostics and display labels.
Do not extract every string or numeric literal. Framework-provided constants are preferred when
their semantics and values match. Keep expected wire strings literal in contract tests so changing
a production constant cannot silently change the expectation.

Run the normal [test suites](testing-strategy.md), including PostgreSQL adapter/contract tests,
and [documentation checks](../documentation-standard.md). See the
[implementation record](../archive/plans/contract-values-centralization-plan.md) and
[dated evidence](../evidence/platform/contract-values-centralization-evidence.md).
