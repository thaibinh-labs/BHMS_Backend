# Centralized error messages implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); [result handling](../../architecture/result-handling.md); [API error contract](../../integration/api-error-contract.md); current source |
| Last reviewed | 2026-11-16 (closed and archived; closure checks not re-run) |

> Closed on 2026-11-16. C0–C4 are delivered; typed `.resx` messages, module factories and the
> API error contract wording are in the current source and guides. The unchecked C5 and
> acceptance items below were not re-run at closure, so they are not claimed as passed.

## Outcome and authority

Centralize BHMS-owned response messages in typed `.resx` resources and module factories. Preserve
the existing `Result` -> `ApplicationError` -> Web Problem Details flow and prepare message access
for future localization. This document plans implementation; it does not establish implemented
behavior or introduce a new business contract.

Follow the [coding standard](../../development/coding-standard.md),
[testing strategy](../../development/testing-strategy.md), and
[documentation standard](../../documentation-standard.md).

### Chosen defaults

- Use neutral `.resx` resources containing the current English wording. Do not add translations
  or request-language negotiation in this increment.
- Keep resource access in the owning existing projects: Application for Common, Properties,
  Users, Access, and Audit messages; Web for generic HTTP titles and existing login rejection text.
- Use Standard RESX Designer-generated properties and commit `.Designer.cs` files. Runtime and
  CLI builds consume committed output; generation uses standard tooling without custom generators.
- Permit message-construction edits in existing Infrastructure Identity/Access implementations.
  Preserve adapter behavior, Identity configuration, persistence, transactions, and retry policy.
- Preserve framework-owned FluentValidation defaults and Identity password descriptions. Full
  localization of these paths is deferred and is not an acceptance claim for this increment.
- Keep existing `ApplicationError` fields and source-compatible shared factory call forms. Add module factory
  methods only where they encapsulate existing semantic messages or explicit audit defaults.

### Compatibility boundaries

Preserve HTTP status, public error codes, RFC type links, English response text, field-key casing,
validation grouping and duplicate handling, optional `currentVersion` behavior, and private
metadata exclusion. Preserve authorization-before-validation, resource visibility, domain
invariants, audit reason values, rollback, constraint classification, and retries.

Public API codes, audit reasons, resource keys, and display text have separate meanings. Never
derive classification or audit policy from a message or resource key. Diagnostic exception text,
canonical business values, provider codes, constraint names, and persisted audit values are not
translation targets.

No new endpoint, public response field, database migration, dependency package, project, generic
repository, or global exception-to-Result conversion is included.

## Current architecture and target flow

The current pipeline already centralizes outcome handling. This work centralizes message ownership
inside that pipeline rather than replacing it with a second error framework.

| Boundary | Current responsibility | Planned change |
| --- | --- | --- |
| Domain | Guard exceptions and semantic lifecycle outcomes | Preserve invariants, diagnostic text, and outcomes |
| Application pipeline | Logging -> authorization -> validation -> handler | Replace custom display text; preserve ordering and aggregation |
| Application factories | Typed errors and explicit module denial defaults | Use typed resources; add semantic factories where justified |
| Mutation executor | Transactions, cleanup, recognized failures, retries, denial completion | Consume the same outcomes; no mechanics or policy changes |
| Infrastructure | Identity translation and PostgreSQL classification | Replace BHMS-owned response text only |
| Web | HTTP mapping, Problem Details, safe exception responses | Resource-backed generic titles; preserve customization |

Target expected-rejection flow:

```text
HTTP request -> authorization -> validation -> handler / existing adapter
    -> typed module message accessor -> existing ApplicationError
    -> existing mutation rejection / audit completion where applicable
    -> ApplicationProblemDetails -> existing HTTP response
```

Unexpected failures continue through the existing exception boundary. Missing resources are
programming faults, not business rejections. Do not convert all Domain/provider exceptions to Results.

### System-wide coverage matrix

"System-wide" covers all existing backend paths constructing BHMS-owned client-facing messages.
Frontend implementation, translated responses, and production deployment are outside this plan.

| Area | Source inventory seeds | Resource/factory owner | Required compatibility checks |
| --- | --- | --- | --- |
| Shared outcomes | `Application/Common/Results`, shared authorization helpers | Common messages; `ApplicationErrors` | Kind, safe detail, null denial defaults, optional version |
| Pagination | `Application/Common/Pagination` and query validators | Common shared text; module filter messages | Bounds, overflow guard, field names, framework defaults |
| Properties | Create/update/status handlers and validators | Properties messages; `PropertyErrors` | Duplicate code, lifecycle, visibility, stale revision |
| Buildings/Floors | `Application/Properties/Hierarchy`, including mutation access | Properties messages; `BuildingErrors` / `FloorErrors` | Ancestry, parent/descendant guards, denial reasons |
| Rooms | `Application/Properties/Rooms`, including mutation access | Properties messages; `RoomErrors` | Property scope, selection validation, duplicate/lifecycle/stale guards |
| Users | `Application/Users` validators, helpers, and factories | Users messages; `UserAccountErrors` | Login duplicates, field limits, password presence, credential fields |
| Access | `Application/Access`, Infrastructure `Identity/Access/AccessService*` | Access messages; `AccessErrors` | Capabilities, assignments, roles, protected Owner, revisions |
| Audit | Query validation, sessions, handlers, cursors | Audit messages; `AuditErrors` | Cursor casing, date filters, reader revision, visibility/masking |
| Identity adapters | User/role translators and BHMS-owned descriptions | Users/Access messages and factories | Code precedence, password descriptions, safe unknown failures |
| HTTP presentation | Problem Details defaults, explicit login rejection, and exception/auth/status-code paths | Web messages | Status/code/type, title/detail precedence, traceId, safe failures |

Paths are relative to `src/`. These are inventory seeds, not an exhaustive file list. Search all
production source during C0 and reconcile additional message-producing paths.

### Literal classification

| Literal category | Treatment |
| --- | --- |
| BHMS-owned response messages | Migrate to typed resources |
| API codes and RFC links | Preserve existing Web constants and mapping |
| Audit reason/action/operation values | Preserve existing catalog and persisted history |
| Identity codes, SQL states, named constraints | Preserve classifier/translator protocol values |
| Domain/programming exception text, startup diagnostics, log templates | Preserve diagnostic ownership; exclude from display resources |
| Canonical statuses, capability keys, field names, resource identifiers | Preserve business/contract values; never translate |
| FluentValidation defaults and Identity password descriptions | Preserve framework ownership and current behavior |

## Implementation design

### Resource layout and access contract

The current authoring/access contract is defined in the
[resource-backed message guidance](../../architecture/result-handling.md#resource-backed-messages).
The user-approved 2026-10-23 follow-up supersedes the original handwritten-accessor decision:

- Keep the six existing `.resx` catalogs, their 78 values, keys, namespaces, and owning assemblies.
- Generate and commit standard `.Designer.cs` files; remove handwritten accessor classes.
- Use generated properties directly for fixed messages and `MessageText.Format` for the six
  composite templates. Preserve argument ordering, GUID formatting, and validation callbacks.
- Remove required-value readers and handwritten-summary validation. Accept standard resource lookup
  semantics; retain resource integrity and standard RESX reader/writer checks.
- Use public generation for Users/Access and internal generation for the other four catalogs.
- Keep existing error factories, business/audit policy, Result flow, and HTTP contracts unchanged.

C0-C4 below record the original checkpoint execution. Their historical handwritten-accessor and
required-value checks are not current authoring requirements. The follow-up verification is recorded
in [Designer migration evidence](../../evidence/error-messages/standard-resx-designer-migration.md).

Resource keys are internal message identifiers, not public business codes. No `MessageKey`,
format arguments, `errorCode`, or new descriptor is added to `ApplicationError` or HTTP responses.

### Factory and default-message rules

- Keep neutral construction in `ApplicationErrors`; module factories own semantic messages and
  explicit existing audit defaults. Factories perform no I/O, rollback, or policy inference.
- Place `PropertyErrors`, `BuildingErrors`, `FloorErrors`, and `RoomErrors` beside their Application
  owners. Introduce methods for existing semantic guards, not pass-through wrappers for every call.
- Construct errors per call when they carry IDs, field collections, revisions, or denial context.
  Do not cache contextual `ApplicationError` instances as static catalog entries.
- The existing concurrency message is an optional compile-time string. Change its parameter to
  `string? message = null` and resolve `message ?? CommonMessages.ConcurrencyConflict` in the method.
  Preserve parameter order/names, named arguments, omitted-message calls, version/denial arguments,
  and explicit non-null overrides. Explicit null now selects the default; document and test this
  narrow internal API adjustment. No other shared factory signature change is planned.
- Preserve existing NotFound wording, GUID `D` formatting, and resource names. Disclosure or wording
  improvements require a separate reviewed change.
- Replace custom validator text through callbacks without changing predicates, bounds, cascade
  behavior, field overrides, or password handling. Do not introduce generic validation abstractions.

### Inventory and evidence contract

At C0, create a dated evidence document under `docs/evidence/error-messages/` and index it. Record
one row per distinct message definition, with all consumers or consumer groups:

| Required column | Purpose |
| --- | --- |
| Source and rejecting guard | Trace current behavior and all call sites |
| Baseline English text/template | Detect unintended wording changes |
| Arguments and formatting | Preserve placeholders, GUIDs, limits, and culture behavior |
| Field key / kind / denial reason | Protect validation, HTTP classification, and audit policy |
| Target accessor / factory | Establish the owning definition |
| Disposition | Migrate, framework-owned, business/protocol constant, or diagnostic exclusion |
| Verification | Name the executable check and its actual result |

An inventory row is complete only when its replacement or exclusion is verified. Do not add
public-code uniqueness tests: this increment introduces no new public codes.

## Checkpoints

Execute C0 through C5 in order. Keep implementation completion separate from acceptance evidence.

| Checkpoint | Deliverable | Exit gate |
| --- | --- | --- |
| C0 | Inventory and baseline | Message producers classified; compatibility expectations recorded |
| C1 | Resource foundation | CLI build and resource/format/fallback checks pass |
| C2 | Application migration | Every Application area reconciled; focused tests pass |
| C3 | Infrastructure and Web migration | Remaining producers reconciled; adapter/HTTP checks pass |
| C4 | Regression verification | Required suites and static checks pass; blockers stay open |
| C5 | Documentation and closure | Evidence linked; required acceptance supported before archival |

Each slice includes focused tests and inventory updates. C4 consolidates regression verification;
it is not the first test gate. A blocked PostgreSQL gate prevents claiming full acceptance.

### C0 — Inventory and compatibility baseline

Completed on 2026-10-22. See the [C0 baseline and inventory](../../evidence/error-messages/centralized-error-messages-c0-baseline.md)
for the exact source baseline, 79 definition records, call-site trace, exclusions, focused tests,
commands, and verification limits. C0 completion does not close C1-C5 acceptance.

- [x] Inspect the current branch, staged and unstaged diff, and relevant module contracts;
  preserve unrelated work.
- [x] Inventory BHMS-owned response messages in Application, Infrastructure Identity/Access,
  and Web; distinguish display text from protocol, audit, and diagnostic literals.
- [x] Record each migration candidate's owner, current text, arguments, field keys, error kind,
  and explicit denial reason in the implementation evidence.
- [x] Identify genuine shared messages; retain separate entries for messages with different
  business meanings even when their current English wording matches.
- [x] Review existing Application error/pipeline, Identity translator, and HTTP contract tests.
  Add focused baseline assertions only where compatibility coverage is missing.

**Acceptance:** The inventory covers the migration targets and intentional exclusions, with
baseline expectations for text and semantic metadata. Do not infer a passing baseline from old
evidence; record any checks actually executed.

### C1 — Typed resource foundation

Completed on 2026-10-22. The [C1 evidence](../../evidence/error-messages/centralized-error-messages-c1-evidence.md)
records six resource sets, 78 included C0 messages, typed access, failure/format/fallback tests,
and CLI verification. Production message consumers are intentionally unchanged until C2/C3.

- [x] Create neutral resource/accessor pairs for Common, Properties, Users, Access, and Audit
  in their Application ownership areas; create a Web pair for generic Problem Details titles.
- [x] Embed resources through the SDK build and use explicit resource base names matching the
  assembly/root namespace. Verify lookup from a command-line build.
- [x] Verify all six source resources include standard reader/writer headers and can be read
  by ResXResourceReader; preserve IDE editor compatibility without enabling code generation.
- [x] Expose named message properties and parameterized methods; keep string lookup keys confined
  to typed accessors. Use property names as keys where applicable.
- [x] Reuse a small Application-owned resource-reading helper for Application resources; Web
  owns its HTTP resource access. Do not add a service locator or a new DI requirement.
- [x] Resolve text using `CultureInfo.CurrentUICulture` and standard resource fallback. Do not
  assign a shared static resource culture or alter process-wide culture defaults.
- [x] Treat missing neutral keys/manifests as programming faults handled by the existing safe
  unexpected-error boundary; never return lookup keys or resource exceptions to clients.
- [x] Preserve existing argument formatting. Retain explicit GUID formats and invariant numeric
  formatting where existing interpolation uses invariant field limits or identifiers.
- [x] Keep FluentValidation named placeholders under FluentValidation formatting; use .NET
  composite formatting only for the six existing composite templates.
- [x] Add focused resource-integrity coverage for referenced keys, nonempty values, argument
  placeholders, and representative neutral-resource fallback.

**Acceptance:** All typed accessors resolve existing English messages without IDE tooling,
new packages, HTTP dependencies in Application, or a new runtime service registration.

### C2 — Application factories, handlers, and validation

Completed on 2026-10-23. The [C2 evidence](../../evidence/error-messages/centralized-error-messages-c2-evidence.md)
records 50 migrated Application definitions, semantic factories, callbacks, the compatibility-constant
exclusion, and fresh regression results. Infrastructure/Web source migration remains in C3.

Area completion checklist:

- [x] Common results, authorization helpers, and pagination messages reconciled.
- [x] Property create/update/status/query validation reconciled.
- [x] Building create/update/status/query and hierarchy-access messages reconciled.
- [x] Floor create/update/status/query and ancestry messages reconciled.
- [x] Room create/update/status/query and mutation-access messages reconciled.
- [x] Users command validators, shared validation rules, and account errors reconciled.
- [x] Access capability/assignment input rules and semantic factories reconciled.
- [x] Audit filters, invalid cursors, reader sessions, and query messages reconciled.

Shared implementation checklist:

- [x] Move shared not-found and default concurrency text into Common resources while retaining
  neutral construction and null audit defaults in `ApplicationErrors`.
- [x] Migrate messages in existing Users, Access, and Audit factories without changing their
  explicit denial defaults.
- [x] Introduce focused Property, hierarchy, and Room error factories where repeated business
  messages or audit defaults justify them; delegate construction to `ApplicationErrors`.
- [x] Replace inline display messages in handlers, mutation-access helpers, pagination, Access
  input rules, and other direct validation helpers with typed messages or module factories.
- [x] Resolve custom validator messages through `WithMessage` callbacks so resource evaluation
  occurs during validation rather than validator construction.
- [x] Preserve all predicates, bounds, ordering, field overrides, field grouping, and existing
  per-path duplicate-message behavior. Do not replace built-in validator rules to change wording.
- [x] Keep the `ApplicationError` representation and `ValidationBehaviour` aggregation contract
  unchanged; do not carry resource keys or formatting arguments over HTTP.
- [x] Leave Domain guard exceptions, broken-invariant diagnostics, and mutation execution
  mechanics unchanged.

**Acceptance:** Migrated Application paths use typed messages or module factories and return
the same rejection kind, English text, field keys, and denial metadata as the baseline.

### C3 — Infrastructure and HTTP presentation

Completed on 2026-10-23. The [C3 evidence](../../evidence/error-messages/centralized-error-messages-c3-evidence.md)
records 29 adapter/Web definition migrations (including a shared C2 definition), retained compatibility
constants, HTTP precedence checks, and mock-backed endpoint/adapter verification.

- [x] User Identity outcome translation and BHMS-owned account messages reconciled.
- [x] Role translation and BHMS-owned protected-role descriptions reconciled.
- [x] Access roles, assignments, reset, account creation, and shared service partials reconciled.
- [x] Web title resources checked across Result, exception, auth, and status-code paths.

- [x] Migrate BHMS-owned message literals in Identity translators and existing Access adapter
  implementations using Application-owned factories/accessors.
- [x] Preserve Identity error-code precedence, password-description forwarding, field grouping,
  and generic sanitization of unknown errors. Do not broaden recognized provider failures.
- [x] Preserve named-constraint classification, transaction cleanup, retry counts, and neutral
  technical concurrency outcomes.
- [x] Move generic Web Problem Details titles to Web resources while retaining status mapping,
  RFC links, fallback reason phrases, and current customization precedence.
- [x] Move the existing login failure title and detail to Web resources, preserving the explicit
  401 response. Retain unused Access message constants as exclusions; do not perform dead-code cleanup.
- [x] Keep endpoint Result mapping, exception handling, binding failures, authentication
  challenge/forbid, and status-code middleware on their existing paths.
- [x] Review remaining inline response messages against the inventory. Record framework-owned
  defaults and diagnostic literals as intentional exclusions rather than claiming full localization.

**Acceptance:** BHMS-owned response messages are centralized across existing layers, with no
adapter-policy, persistence, or public HTTP contract change.

### C4 — Executable verification

Completed on 2026-10-23. The [C4 evidence](../../evidence/error-messages/centralized-error-messages-c4-evidence.md)
records a warning-free Release build, 976 passing cases across all six suites (375 backed by real
PostgreSQL), source-reader compatibility, and repository checks. Two opt-in volume benchmarks
were not executed; C5 remains open.

- [x] Restore solution dependencies and local tools if needed; build Release without warnings
  or errors, then run test projects sequentially as documented.
- [x] Run Domain unit tests to verify unchanged invariants.
- [x] Run Application unit tests covering factories, custom validators, pipeline ordering,
  field-key casing, message grouping, resource formatting, and audit metadata.
- [x] Run Infrastructure unit tests covering Identity classification, password descriptions,
  safe unknown-error responses, and resource use from the consuming assembly.
- [x] Run Web functional tests covering statuses, public codes, content type, titles/details,
  validation fields, metadata exclusion, unexpected errors, and `currentVersion` compatibility.
- [x] Retain HTTP/OpenAPI response schemas and routes; do not update contract expectations to
  accommodate an unintended change.
- [x] Verify neutral fallback under another UI culture and restore culture after each test.
  Do not modify shared process culture settings in parallel tests.
- [x] Run Application functional and Infrastructure integration suites with real PostgreSQL
  to verify affected workflows, denial audits, rollback, and concurrency behavior.
- [x] Run CSharpier, the documented IDE0011 verification, and `git diff --check`; inspect the
  final diff for unrelated edits, secrets, and generated artifacts.

Use the repository's documented command sequence after restore:

```powershell
dotnet restore BHMS_Backend.slnx
dotnet tool restore

dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet csharpier check .
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes
git diff --check
```

Docker Desktop is required for the PostgreSQL suites. If they cannot execute, leave their
acceptance unchecked and report the exact limitation. Unit and in-process tests do not prove
database behavior. No frontend or deployment verification is implied.

### C5 — Documentation and completion

- [ ] Update the result-handling guide with message ownership, typed access, formatting,
  factory responsibilities, and intentional framework-owned exclusions.
- [ ] Clarify in the API error contract that public codes and audit reasons remain invariant;
  localization readiness does not mean translated responses are enabled.
- [ ] Add dated implementation evidence with baseline, exact commands/results, environment,
  and any unresolved PostgreSQL acceptance; link it from this plan and the documentation index.
- [ ] Run `pwsh -File scripts/Test-Documentation.ps1` and `git diff --check` after documentation
  edits have settled.
- [ ] Review every checkpoint against actual implementation and evidence. Archive the plan
  only when required acceptance is complete, preserving deferred localization work explicitly.

## Required scenario matrix

Use existing tests where they already prove the scenario. Add focused assertions only for missing
compatibility coverage or the new resource behavior; do not duplicate entire workflow suites.

| Boundary | Required scenarios | Acceptance |
| --- | --- | --- |
| Resource integrity | Every typed member resolves; values nonempty; composite templates exercised through MessageText.Format | No missing key/manifest, leaked key, or placeholder mismatch |
| Culture and formatting | English neutral fallback under `vi-VN`; GUID/limit formatting; validator callbacks | Baseline English text preserved; test-local culture restored in finally |
| Factory defaults | Omitted/null/explicit concurrency message, named denial/version arguments | Existing call forms compile; default uses resource; explicit overrides preserved |
| Factory metadata | NotFound, duplicate, lifecycle, concurrency, validation, module factories | Same kind, fields, safe text, explicit denial reason, and defensive-copy behavior |
| Pipeline | Anonymous, forbidden, hidden resource, malformed authorized input | Authorization first; exact field grouping/casing; no extra denied events |
| Hierarchy and Rooms | Duplicate keys, stale revisions, blocked state transitions, invalid selections | Same public category and audit policy; no partial mutation |
| Users and Access | Duplicate login/role, protected Owner, invalid grants/assignments | Same rejection classification, field names, visibility, and denial defaults |
| Identity translation | Mixed known errors, concurrency, password mismatch/policy, unknown errors | Existing precedence; `currentPassword` grouping; password descriptions preserved; safe fallback |
| Audit reads | Invalid cursor, date validation, changed authority/revision, hidden detail | Existing lowercase cursor key, field casing, masking and no denied-write behavior |
| HTTP Results | Each ApplicationErrorKind; custom safe detail; generic optional version | Same status/code/type/content type and metadata exclusion |
| HTTP framework paths | Invalid JSON/required member, challenge/forbid, empty 404, unexpected exception | Same safe Problem Details; no request/provider/stack details |
| Customization/OpenAPI | Existing title/type/code precedence and response schemas | Resource defaults do not overwrite existing values; no schema changes |
| PostgreSQL | Rollback after intermediate saves, named constraints, explicit stale and technical races | Existing denial atomicity, retry counts, no version recovery reads or disclosure |

Because this is a compatibility refactor, tests may assert baseline message text for migrated
messages. Keep those assertions focused; client branching must still depend on status/public code.
Do not replace expected strings in tests with the same accessor under test, which would hide text
regressions. Resource integrity checks complement, rather than replace, fixed baseline assertions.

## Delivery, recovery, and completion

### Suggested implementation slices

Deliver slices in this dependency order. A slice is reviewable only with its inventory updates and
focused verification. Commit only when the user requests commits or the active workflow authorizes it.

1. C0 baseline, then C1 helpers/resources and integrity tests.
2. Common defaults and Properties/Building/Floor/Room factories, handlers, and validators.
3. Users, Access, and Audit Application messages and validators.
4. Identity/Access adapters and Web generic titles.
5. Consolidated regression evidence and contributor/API guidance.

Do not mix transaction, authorization, audit, schema, or business-policy redesign into these slices.
If baseline inspection exposes a conflict with an approved specification, record it and separate
the corrective work instead of silently changing behavior during message extraction.

### Rollout and recovery

- [ ] Review the final inventory for every backend producer and every intentional exclusion.
- [ ] Verify resource manifests exist in Release build output, including access through Infrastructure.
- [ ] Confirm no configuration, language negotiation, client migration, or database step is required.
- [ ] Keep production deployment outside implementation acceptance unless separately requested.
- [ ] If deployment is later authorized, use the existing release workflow and safe telemetry; check
  for resource lookup failures and generic unexpected-error regressions without logging message arguments.
- [ ] Recover a faulty release through the existing application rollback process. This refactor adds
  no persisted schema or data conversion to reverse. Do not discard unrelated checkout changes.

### Definition of done

- [ ] Every inventory row is migrated or has an explicit justified exclusion.
- [ ] All six resource/accessor pairs resolve through CLI-built assemblies.
- [ ] Semantic factories own existing business text and explicit audit defaults consistently.
- [ ] Custom validator callbacks preserve behavior and field contracts.
- [ ] Public HTTP/OpenAPI contracts and English response behavior remain compatible.
- [ ] Domain, provider classification, persistence, retry, audit, and cancellation behavior is preserved.
- [ ] Required unit, in-process HTTP, and real PostgreSQL suites have recorded passing results.
- [ ] Formatting, documentation validation, and diff checks pass after final edits.
- [ ] Owning guides, central index, dated evidence, and checkpoint checkboxes agree.
- [ ] Any remaining issue or unavailable verification is stated; full acceptance is not claimed while
  a required gate remains open. Deferred translations do not block this increment.

## Deferred localization work

- Translated resources and supported-language policy.
- Request-language negotiation and localization middleware configuration in Web.
- FluentValidation default-message localization and an Identity `ErrorDescriber` strategy.
- A future `IStringLocalizer` adapter behind typed message access if required; this increment
  neither introduces that dependency nor promises it covers framework-owned messages.
- Descriptor-based errors carrying message identifiers and arguments to Web. Reconsider only
  for a concrete need to render one application outcome in multiple languages or channels.

## Status and evidence

C0 is complete: the [dated baseline evidence](../../evidence/error-messages/centralized-error-messages-c0-baseline.md)
records the inventory and passing Application/Infrastructure unit and in-process Web tests.
C1 is complete: [resource foundation evidence](../../evidence/error-messages/centralized-error-messages-c1-evidence.md)
records six typed resource sets and fresh infrastructure-free checks.
C2 is complete: [Application migration evidence](../../evidence/error-messages/centralized-error-messages-c2-evidence.md)
records resource-backed Application consumers and preserved semantic/audit/validation behavior.
C3 is complete: [adapter and Web evidence](../../evidence/error-messages/centralized-error-messages-c3-evidence.md)
records active producer centralization across existing layers.
C4 is complete: [executable verification evidence](../../evidence/error-messages/centralized-error-messages-c4-evidence.md)
records passing unit, in-process HTTP, real PostgreSQL, resource-reader, and repository checks.
C5 remains unchecked: final owning-guide/API-contract updates and initiative closure remain open.
No deployment, benchmark, or translated-response acceptance is claimed.
Future checkpoints must report their own execution evidence.
