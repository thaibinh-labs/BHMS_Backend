# Application result handling - contributor guidance

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Application / result pipeline and Web error mapping |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-03 (localized resources and HTTP presentation; verification recorded separately) |

Conventions for application outcomes, Web contracts, and transaction ownership.

## 1. Responsibilities between layers

| Layer | Contract and responsibility |
| --- | --- |
| Domain | Business invariants and lifecycle outcomes; no Application or HTTP dependency |
| Application | `Result`/`Result<T>`, shared error construction, module-owned semantic factories and DTOs, authorization, validation, orchestration, transaction/audit decisions |
| Infrastructure | Existing application ports, EF/Identity/provider translation, persistence, protected cursor encoding; retain meaningful snapshots, predicates and nullable reads |
| Web | Request/Response models, mechanical mapping, success status/Location and Problem Details; framework-owned authentication remains framework-owned |

Application payload names end in `Dto`, `SummaryDto`, or a purpose-specific `Dto`.
Keep semantic internal names such as `UserAccountSnapshot`, `PropertyAccess`, `PropertyScope`,
`AuditStoredDetail`, and `AuditCursor`. Do not wrap every predicate or internal lookup in Result.

Web owns input/output records, including nested account assignments and Audit actor/change values.
Map Web inputs to Application requests or port arguments. Map successful DTOs to Web responses.
Preserve incoming nulls for validation and credential whitespace. Do not map commands into entities
or use mapping profiles to authorize, mutate, produce audit snapshots, or mask evidence.

OpenAPI uses the framework's default schema identifiers derived from Web contract types.
Verify schema changes with HTTP/OpenAPI contract tests.
There is no Result/success envelope over HTTP.

## 2. Shared outcomes and errors

Use `Application.Common.Results.Result` for successful completion without a payload and
`Result<T>` for non-null successful data. Both are sealed and immutable with private constructors.
Use explicit `Success`/`Failure` factories. Access `Value` only after success and `Error` only after
failure; invalid access is a programming error. Use immutable DTOs and explicit snapshot copying:
the wrapper does not make an arbitrary payload immutable.

```csharp
return Result<PropertyDto>.Success(dto);
return Result<PropertyDto>.Failure(ApplicationErrors.Concurrency());
return Result.Success();
```

`ApplicationError` contains:

| Member | Meaning |
| --- | --- |
| Kind | Validation, Unauthenticated, Forbidden, NotFound, Duplicate, Lifecycle, Concurrency |
| SafeMessage | Optional deliberately safe text; no provider/request/credential details |
| FieldErrors | Validation-only, defensively copied field/message collections; exact casing |
| CurrentVersion | Compatibility-only optional Concurrency string; current mutations omit it |
| DenialReasonCode | Optional internal audit reason, independent of public HTTP code |

Construct errors at their actual rejecting guard using `ApplicationErrors` for shared categories.
Keep module factories for business-specific text or explicit audit defaults, including Property and
hierarchy lifecycle outcomes, Users account policy, Access policy, and Audit cursor errors. Shared
factories default denial metadata to null; they never infer an audit reason. Module factories
delegate construction while preserving their explicit policy. `ApplicationError` retains constructor
invariants and defensive copying. No factory performs authorization, rollback, auditing, or retries.
Do not infer business/audit classification from message text, field names, or a catch-all validation
category. Keep HTTP types, exception
objects, raw requests, credentials, and arbitrary metadata out of errors.

### Resource-backed messages

BHMS-owned response text is authored in neutral English `.resx` files and complete Vietnamese
`.vi.resx` satellites in the owning project:
Application Common, Properties, Users, Access, and Audit; generic HTTP titles and login copy in Web.
Use Standard RESX Designer-generated properties directly for fixed messages. Use the internal
`MessageText.Format(string template, params object?[] args)` helper for .NET composite templates;
it delegates to `string.Format(CultureInfo.InvariantCulture, ...)`. Preserve GUID formats and
argument order, especially `CommonMessages.NotFound`, whose slots are `(id, resource)`.
Leave FluentValidation named placeholders to FluentValidation. Evaluate custom validation messages
inside existing `WithMessage` callbacks, preserving predicates, order, field names, and grouping.

Each neutral `.resx` has standard `Generator`, `LastGenOutput`, and `CustomToolNamespace` project
metadata plus a dependent generated `.Designer.cs`. Use `ResXFileCodeGenerator` for internal catalogs;
Users and Access use `PublicResXFileCodeGenerator` because Infrastructure consumes them. Public
catalog generation exposes all of their resource properties; do not add visibility wrappers.
Keep existing namespaces and manifest names. No custom generator, metadata schema, runtime lookup
helper, or DI service is needed.

In Visual Studio, edit the resource through the standard resource editor; save or use **Run Custom
Tool** to regenerate its Designer file. Commit the `.resx` and generated `.Designer.cs` together.
Never hand-edit generated properties or summaries. CLI builds compile committed Designer source
and embed the resources; `dotnet build` does not run the Visual Studio single-file generator.
For command-line authoring on Windows with the .NET Framework SDK tools installed, Microsoft's
`ResGen.exe` supports the same standard
strongly typed builder with `/str:C#,namespace,class,output.Designer.cs` and `/publicClass` for public
catalogs. Direct Designer generation remains a development-time requirement, not a runtime dependency.

Leave generated static `Culture` properties unset so lookups use `CurrentUICulture` and standard
resource fallback. Do not cache resolved messages or set process-wide culture defaults. Accept
standard lookup behavior: missing keys return null, empty/whitespace values pass through, and
missing manifests can throw standard resource exceptions. Invalid format templates retain
`string.Format` exceptions. Do not add required-value checks or fallback text. Resource checks
keep authored catalogs complete and nonempty without changing runtime lookup semantics.
No resource keys or raw lookup/format arguments are added to `ApplicationError` or HTTP responses.
Web negotiates `en`/`vi` through `Accept-Language` while retaining invariant data culture.
Public validation rules have explicit resource callbacks; the registered Identity describer owns
known password descriptions. Unknown provider descriptions remain safe generic text. Diagnostic
exceptions/logs and machine-readable contract values remain language-independent. Audit display
metadata intentionally stays neutral. See [backend localization](backend-localization.md).
Independent expected-text regression assertions are compatibility checks, not another editable
message catalog.

Audit reason codes are explicit internal policy on the rejecting path. They are separate from
localized display text and public HTTP error codes: never derive, translate, or serialize an audit
reason from a message or resource key. A language change may change display text, but must not alter
error kind, HTTP status, public `code`, field keys, authorization, or audit outcome.

Unknown provider failures, audit-contract/persistence failures, broken invariants, and cancellation
remain exceptional. Translate only recognized Identity codes and named database constraints where
their meaning is known. There is no compatibility behavior or legacy Result conversion helper.

## 3. Pipeline, logging, and HTTP

All Application MediatR requests return the shared outcome contract. The registered pipeline is:

```text
LoggingBehaviour -> AuthorizationBehaviour -> ValidationBehaviour -> Handler
```

Authorization and validation use the typed failure factory from `IApplicationResult<TSelf>`.
Anonymous/forbidden/hidden-resource rejection stops the pipeline. Property collection handlers still
apply authoritative scope before SQL filtering/paging, as required by their established policy.
Validators preserve field keys, group distinct messages, and add no denied event.
Authorization owns pre-handler mutation denials; a stopped handler cannot write the same denial again.
All behaviors forward cancellation. Audit-write faults propagate rather than becoming rejection Results.

Returned failures are logged as `Rejected`; successes as `Succeeded`. Exceptions are `Failed`,
except caller-requested cancellation, which is `Canceled`. Logs/traces use existing allowlisted
context and never serialize the payload, error messages, field errors, audit reason, or credentials.

Web checks the outcome and calls `ApplicationProblemDetails.ToHttpResult` for failures.
Unexpected exception handling remains centralized and safe; bearer authentication and authorization
middleware retain their own challenge/forbid behavior.

| Kind | HTTP / public code |
| --- | --- |
| Validation | 400 / validation_failed, with field errors |
| Unauthenticated | 401 / authentication_required |
| Forbidden | 403 / forbidden |
| NotFound | 404 / resource_not_found |
| Duplicate | 409 / duplicate_resource |
| Lifecycle | 409 / lifecycle_conflict |
| Concurrency | 409 / concurrency_conflict; current mutations omit currentVersion |

Only deliberately safe missing/conflict messages become `detail`. Internal denial metadata is never
serialized. All errors retain the shared content type, titles, codes, and trace correlation.
A completion Result maps to its endpoint's established success behavior, not automatically to 204.

## 4. Transactions, audit, and retries

All mutation paths use the scoped `MutationExecutor` with a fixed module profile.
It owns transaction lifecycle, cleanup, and independent denial completion; modules own guards,
domain changes, and success audit staging. The Users runner retains ordered account locks and
authorization; Access `ChangeAsync` retains management/visibility checks and direct-port signatures.
Never return a failed Result while a coordinator still commits normal callback returns.

| Outcome | Transaction/audit behavior |
| --- | --- |
| Success | Save and commit business changes and required success audit atomically |
| Guard rejection | Roll back/dispose and clear tracking before one required independent denial |
| Malformed authorized input | Field errors, no business writes or denied event |
| Read rejection | No new denied-audit behavior |
| Retryable provider failure | Roll back/reset; apply the fixed profile, then return neutral conflict on exhaustion |
| Unexpected/cancellation/audit fault | Roll back and propagate; never claim an audit was durably written |

A failed callback must stop final SaveChanges/commit and undo intermediate Identity/EF saves.
Cleanup or required denied-write faults escape without retry/reclassification.
Module coordinators mark explicit stale guards using their known business reason and the typed
attempt helper. The executor completes required denials; no universal audit pipeline infers policy.
Use `MutationAudit.Capture` to store explicitly supplied actor/resource context, then
`MutationAudit.PrepareDenialAsync` to construct minimized denial drafts from that context.
The request overload copies only operation/workflow metadata; modules still resolve the actor,
choose authoritative IDs (including null), and select explicit reasons. Neither helper performs reads.
`ApplicationErrors.Concurrency()` owns the default safe message; explicit messages and optional
versions remain available for generic compatibility.

| Module | Execution policy |
| --- | --- |
| Properties/hierarchy | One attempt; raw EF/serialization/deadlock returns neutral concurrency; explicit stale revisions and named duplicate keys produce one denial |
| Users/accounts | Three total serialization/deadlock attempts; exhaustion/raw concurrency returns neutral conflict without denial |
| Access | Three total serialization/deadlock attempts; raw EF/Identity concurrency is immediate, without retry or denial |

All mutation conflicts omit `currentVersion` and perform no version recovery query. Property/hierarchy
DTOs are projected after commit. Account/access DTOs are prepared from their transaction's authoritative
reads/Identity saves and released only after commit; their opaque revisions remain unchanged. The typed stale-rejection
helper marks explicit client mismatches; technical failures carry no denial reason. The six
resource-specific stale/duplicate reasons are listed in the [hierarchy contract](../integration/properties/hierarchy-contract.md).

Access explicit stale revisions and duplicate roles use additive `access.concurrency_conflict` and
`access.duplicate_role` reasons. Self-change, protected Owner, grant authority, scope, unknown-key,
and invalid-assignment guards retain their explicit reasons. Protected Owner state/last-Owner guards
use Lifecycle; malformed input has no denial metadata. Historical records are not rewritten.

## 5. Complete mutation example

Follow [SetBuildingStatusCommandHandler](../../src/Application/Properties/Hierarchy/Buildings/Commands/SetBuildingStatus/SetBuildingStatusCommandHandler.cs),
its request/validator, and [Buildings](../../src/Web/Endpoints/Buildings.cs):

1. Web binds `BuildingLifecycleRequest` and sends the Application command.
2. The pipeline authenticates and resolves the required capability/Property context before validation.
   A pre-handler mutation denial is recorded once; malformed authorized input returns field errors.
3. The shared executor opens a Serializable transaction; the handler resolves authoritative access
   and resource ancestry through the module hierarchy helper.
4. Stale revision, parent/descendant state, and Domain lifecycle outcomes become module errors.
   The Domain rejected transition leaves state unchanged.
5. Rejection cleanup completes before one required independent denial. Explicit stale revisions
   are audited; raw concurrency is not. Neither path reloads or discloses a current version.
6. The handler stages explicit audit changes; the executor saves/commits atomically and then
   projects the committed entity to `BuildingDto`.
7. Web maps the successful DTO to `BuildingResponse` or maps the error to Problem Details.

The transport pattern is:

```csharp
var result = await sender.Send(new GetBuildingQuery(propertyId, buildingId), cancellationToken);
return result.IsFailure
    ? result.Error.ToHttpResult()
    : TypedResults.Ok(mapper.Map<BuildingResponse>(result.Value));
```

Account onboarding runs through the account runner inside the shared executor transaction. Access keeps direct Application
ports instead of requiring a MediatR migration. `UpdateScopedRoleAsync` owns role/path relationship
checks and preserves visibility resolution before write-capability authorization.

## 6. Audit reads and pagination

All four Audit queries return Results with module DTOs. `IAuditReadStore` still returns scoped rows
and nullable stored detail; it is not a second use-case boundary. `AuditReadAccess` returns explicit
authorization/revision outcomes; `AuditSearchNormalizer` owns normalization and cursor outcomes.
Invalid protection/JSON/context returns the same
`cursor` validation error, without exposing token internals.

The read flow is authorization -> normalize/protect filters -> authorize any cursor-only Property ->
scoped SQL read -> explicit reader-specific masking -> final reader-revision check -> DTO ->
Web response. A changed revision withholds the materialized response. Failed reads add no denial.

Keep `AuditStoredDetail` internal. `AuditReadProjector` applies the approved field/reference/reason
and actor-access policy before `AuditMappingProfile` maps a safe detail to its Web response.
Unknown historical fields/actions remain masked even for Owner. Never map stored detail directly
to a response or use historical actor capabilities as current reader authority.

`PagedResult<T>` retains items/totalCount/page/pageSize and scope/filter-before-count behavior.
`AuditPage<T>` retains protected keyset continuations, effective dates, reader/revision/purpose/
filter binding, and no totals. Cursor protection purpose, JSON state, timestamp precision, and seek
ordering remain unchanged. Neither pagination form promises a database snapshot.

## 7. Extension and verification checklist

- Define the module request/DTO, semantic errors where needed, and explicit audit ownership first.
- Keep Request/Response models in Web and use the owning AutoMapper profiles for mechanical mapping.
- Preserve nulls, field casing, authorization order, and endpoint success behavior; review schema changes.
- Check every callback Result before final save/commit; retain locks, retries, invalidation, and masking.
- Test typed authorization/validation, denial ownership, cancellation, and failure propagation.
- Use PostgreSQL for rollback, races, constraints, scope/projection/seek behavior; mocks do not prove it.
- Run the affected suites and HTTP/OpenAPI contract tests; report execution and limitations.

`ResultArchitectureTests` checks Application request outcomes and Web-owned request/success metadata,
including nested payloads, and rejects legacy outcome/bridge types. These checks complement actual
HTTP, masking, provider, and transaction tests. Evidence and commands are in
[result-handling-c5-evidence.md](../evidence/result-handling/result-handling-c5-evidence.md).
