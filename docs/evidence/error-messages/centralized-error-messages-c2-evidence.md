# Centralized error messages C2 Application migration evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Application module errors and validation |
| Authority | [Implementation plan](../../implementation/plans/centralized-error-messages-plan.md); [C0 inventory](centralized-error-messages-c0-baseline.md); [C1 foundation](centralized-error-messages-c1-evidence.md); [API error contract](../../integration/api-error-contract.md) |
| Last reviewed | 2026-10-23 (C2 Application migration, local tests, and static verification; C3-C5 remain open) |

## Execution context

- Execution date: 2026-10-23, Asia/Saigon.
- Branch: `main`; baseline commit: `148251113cca30f965302bcf91d07473c760b7c3`.
- C0/C1 work was already staged at entry. No staged content was reset, amended, or committed.
  C2 changes remain separate in the working tree.
- Environment: Windows, PowerShell, .NET SDK 10.0.400; Release test assemblies target net10.0.
- Initial staged diff SHA-256:
  `0856aa9d31ca62437c7e1e861b23c35ce01513d1cd2e7f3f6e44209815fc6756`.
- Scope: Application consumers, semantic factories, focused Application tests, migration ledger,
  and checkpoint documentation. No Infrastructure/Web consumer migration is included.
- C1 resource XML, values, editor headers, typed-accessor definitions, project references, and
  service registrations are unchanged.

## Delivered behavior and compatibility

Migrated **50 Application message definitions** from C0 through the existing typed resources.
Changes touch 28 existing Application files, add four internal module factory classes, and add
two focused test classes. Existing current-caller English text and rejection behavior are preserved.

### Shared construction and module policy

- ApplicationErrors.NotFound delegates text formatting to CommonMessages.NotFound, retaining its
  resource argument, Guid D format, and optional caller-owned denial metadata.
- ApplicationErrors.Concurrency now takes `string? message = null` and resolves the default in
  the factory. Omitted and explicit-null messages use the neutral resource; explicit non-null
  overrides, named arguments, currentVersion, and denialReason remain supported.
- **Intentional internal adjustment:** explicit null previously left SafeMessage absent and now
  selects the default. This was selected in the plan and is covered by new tests. Existing
  production callers omit the message or supply non-null text; no HTTP shape/code change is added.
- PropertyErrors, BuildingErrors, FloorErrors, and RoomErrors own 13 existing duplicate/lifecycle
  messages with their exact existing audit reasons. No generic repository/error framework,
  transaction operation, or new business predicate is introduced.
- AccessErrors adds last-active-Owner and protected-Owner factories; UserAccountErrors adds
  last-active-Owner and reactivation-assignment factories. Their existing duplicate factories
  and AuditErrors.InvalidCursor now use typed resources.
- Shared factories still default denial metadata to null. Only module factories choose explicit
  reasons. Stale revision guards retain their original reason and error-identity marking.

### Validators and direct consumers

All **27 custom WithMessage declarations** now use callbacks so lookup occurs during validation.
Predicates, limits, cascade behavior, property-name overrides, rule order, duplicate handling,
password whitespace, and framework-owned validation defaults remain unchanged.

Direct Access shape checks and staff-onboarding field errors use typed messages without changing
dictionary construction, field keys, or explicit denial metadata. Resource visibility/read-session
guards that already contain no display literals continue using the shared factories.

`UserAccountPolicy.LastActiveOwnerError` remains a public const compatibility declaration.
Its active status-handler consumer now calls UserAccountErrors.LastActiveOwner. No production
consumer remains for the constant; retaining it avoids removing a public C# member or changing
its compile-time semantics. This is the one intentional remaining C0 message literal in
Application outside the resource/accessor areas, not an active response producer.

### Unchanged boundaries

- Result/ApplicationError representation and ValidationBehaviour grouping/copy semantics.
- Authorization order, scope/visibility checks, audit reason values and event production.
- Domain invariants, named-constraint classification, retry profiles, transaction cleanup,
  rollback/commit, stale marking, and optional version disclosure.
- HTTP routes, schemas, machine-readable codes, safe exception handling, and Web title precedence.
- Infrastructure Identity/Access and Web direct message literals: their source migration is C3.

## Definition migration ledger

C0 contains each original text/template, field key, reason, and source location. The table below
records the active Application replacement for every Application-owned C0 definition. It does not
claim migration of Infrastructure/Web-only definitions or change the historical C0 record.

| C0 ID | Application target after C2 | Consumer treatment |
| --- | --- | --- |
| E01 | `CommonMessages.NotFound(resource, id)` | Shared factory formats ID/resource at call time |
| E02 | `CommonMessages.ConcurrencyConflict` | Shared factory resolves omitted/null default at call time |
| E03 | `CommonMessages.PageOffsetOutOfRange` | Typed lookup; custom validator use is a callback |
| E04 | `PropertyErrors.DuplicateCode()` | Semantic factory retains explicit kind/reason |
| E05 | `PropertyErrors.InvalidTransition()` | Semantic factory retains explicit kind/reason |
| E06 | `BuildingErrors.DuplicateCode()` | Semantic factory retains explicit kind/reason |
| E07 | `BuildingErrors.ParentInactive()` | Semantic factory retains explicit kind/reason |
| E08 | `BuildingErrors.ActiveDescendants()` | Semantic factory retains explicit kind/reason |
| E09 | `BuildingErrors.InvalidTransition()` | Semantic factory retains explicit kind/reason |
| E10 | `FloorErrors.DuplicateCode()` | Semantic factory retains explicit kind/reason |
| E11 | `FloorErrors.ParentsInactive()` | Semantic factory retains explicit kind/reason |
| E12 | `FloorErrors.ActiveRooms()` | Semantic factory retains explicit kind/reason |
| E13 | `FloorErrors.InvalidTransition()` | Semantic factory retains explicit kind/reason |
| E14 | `RoomErrors.DuplicateCode()` | Semantic factory retains explicit kind/reason |
| E15 | `RoomErrors.AncestorsInactive()` | Semantic factory retains explicit kind/reason |
| E16 | `RoomErrors.InvalidTransition()` | Semantic factory retains explicit kind/reason |
| E17 | `PropertyMessages.FloorRequiresBuilding` | Typed lookup; custom validator use is a callback |
| E18 | `PropertyMessages.CodeRequired` | Typed lookup; custom validator use is a callback |
| E19 | `PropertyMessages.CodeTooLong(maxLength)` | Typed lookup; custom validator use is a callback |
| E20 | `PropertyMessages.CodeControlCharacters` | Typed lookup; custom validator use is a callback |
| E21 | `PropertyMessages.NameRequired` | Typed lookup; custom validator use is a callback |
| E22 | `PropertyMessages.NameTooLong(maxLength)` | Typed lookup; custom validator use is a callback |
| E23 | `PropertyMessages.NameControlCharacters` | Typed lookup; custom validator use is a callback |
| E24 | `PropertyMessages.AddressTooLong(maxLength)` | Typed lookup; custom validator use is a callback |
| E25 | `PropertyMessages.AddressControlCharacters` | Typed lookup; custom validator use is a callback |
| E26 | `PropertyMessages.DescriptionTooLong(maxLength)` | Typed lookup; custom validator use is a callback |
| E27 | `PropertyMessages.DescriptionControlCharacters` | Typed lookup; custom validator use is a callback |
| E28 | `PropertyMessages.LifecycleReasonRequired` | Typed lookup; custom validator use is a callback |
| E29 | `PropertyMessages.ReasonControlCharacters` | Typed lookup; custom validator use is a callback |
| E30 | `PropertyMessages.UpdatedNameRequired` | Typed lookup; custom validator use is a callback |
| E31 | `PropertyMessages.UpdatedAddressTooLong` | Typed lookup; custom validator use is a callback |
| E32 | `PropertyMessages.UpdatedDescriptionTooLong` | Typed lookup; custom validator use is a callback |
| E33 | `UserMessages.StaffAssignmentsReadable` | Typed lookup; custom validator use is a callback |
| E34 | `UserMessages.ValidEmailRequired` | Typed lookup; custom validator use is a callback |
| E35 | `UserMessages.AssignmentShapeRequired` | Typed lookup; custom validator use is a callback |
| E36 | `UserAccountErrors.ReactivationRequiresAssignment()` | Semantic factory retains explicit kind/reason |
| E37 | `UserAccountErrors.DuplicateLogin()` | Semantic factory retains explicit kind/reason |
| E38 | `UserAccountErrors.LastActiveOwner()` | Active guard migrated; legacy public const retained |
| E39 | `UserMessages.AccountTextRequired(maxLength)` | Typed lookup; custom validator use is a callback |
| E40 | `UserMessages.PasswordRequired` | Typed lookup; custom validator use is a callback |
| E42 | `AccessErrors.DuplicateRole()` | Semantic factory retains explicit kind/reason |
| E43 | `AccessMessages.FieldRequired` | Typed lookup; custom validator use is a callback |
| E44 | `AccessMessages.CapabilityRequired` | Typed lookup; custom validator use is a callback |
| E45 | `AccessMessages.CapabilitiesUnique` | Typed lookup; custom validator use is a callback |
| E46 | `AccessMessages.AssignmentsUnique` | Typed lookup; custom validator use is a callback |
| E47 | `AccessErrors.LastActiveOwner()` | Semantic factory retains explicit kind/reason |
| E48 | `AccessErrors.ProtectedOwnerInvariant()` | Semantic factory retains explicit kind/reason |
| E69 | `AuditErrors.InvalidCursor()` | Semantic factory retains explicit kind/reason |
| E70 | `AuditMessages.PairedDatesRequired` | Typed lookup; custom validator use is a callback |
| E71 | `AuditMessages.DateOrderInvalid` | Typed lookup; custom validator use is a callback |

Users last-Owner and Access last-Owner text retain separate resources and factories. Hierarchy
parent/descendant messages likewise retain their resource-specific error kind and explicit reason.
No audit or public-code policy is inferred from matching English text.

## Verification and tests

Added **29 cases**:

- ModuleErrorMessageTests: 17 factory baselines for exact kind, English text, denial reason,
  empty field errors, and absent currentVersion; two culture cases for shared runtime defaults,
  explicit null/override, named metadata, and NotFound formatting.
- ApplicationMessageConsumerTests: ten culture cases validating actual Property, Room, Users,
  Access, Audit, and pagination consumers. These preserve case-sensitive fields, nested keys,
  independent errors, current length limits, and null audit defaults for shape errors.
- Validators are constructed before the culture selection in the consumer tests. Source review
  independently verifies callback lookup. English neutral fallback under vi-VN is tested;
  translated outputs or negotiation are not claimed.

The current staged C1 resource fixtures consolidate cases compared with earlier recorded runs.
Today's totals below are fresh execution counts, not additions to the historical C1 totals.
Existing staged test content was preserved; a lower total than an earlier run is not a skipped-test
claim or a removal performed by C2.

### Static checks

A read-only source normalization compared 26 existing producer files against the staged baseline:
expanded the 17 factory mappings to their original semantic calls, mapped typed lookups/callbacks
back to the original literals, accounted for the documented concurrency-default adjustment, and
ignored imports/layout. **No mismatches** remained. The two expanded existing factory files and
four new factory files are covered by direct semantic tests.

The literal inventory rescan found only the preserved last-Owner constant. Custom callbacks total
27. Infrastructure, Web, Domain, Common/Persistence, and Common/Behaviours have no C2 source edits.

This normalization is a focused one-time review aid, not an analyzer, generated source, or proof
of database behavior. Static checks complement executable Application/HTTP regression tests.

## Commands and results

Commands ran locally on 2026-10-23. Existing dependency/tool assets were used; no restore was needed.
The changed files were formatted before the Release build, and test projects ran sequentially.

| Command / inspection | Result |
| --- | --- |
| Git status, HEAD, staged/unstaged review | Baseline above; C0/C1 staged work preserved |
| `dotnet csharpier format` on 28 edited Application files, four new factories, and two new tests | Formatted 34 files; no broad rewrite |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore -v quiet` | Passed: 0 warnings, 0 errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 386; failed: 0; skipped: 0 |
| `dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 48; failed: 0; skipped: 0 |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 65; failed: 0; skipped: 0 |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 88; failed: 0; skipped: 0 |
| `dotnet csharpier check .` | Passed: 442 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed: exit 0, no changes |
| Producer normalization / remaining-literal review | 26 files match after planned transformations; one explicit compatibility-constant exclusion |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed: 80 pages, 633 local targets, 0 errors, 0 warnings |
| `git diff --check`, new-file encoding, scope, and staged-diff fingerprint review | Passed; 30 edited tracked files and seven new files; original staged fingerprint unchanged |

Total executed cases: **587**, all passed with no skips. Unit tests use doubles at external
boundaries; Web tests run in process. No PostgreSQL, live login, frontend, CI, deployment, or
performance evidence is implied.

## Acceptance and remaining work

- [x] All eight C2 areas reconciled against C0: Common, Property, Building, Floor, Room, Users, Access, Audit.
- [x] All 50 active Application definitions route through typed resources/module factories.
- [x] Custom validators use callbacks and preserve existing input/rule/field contracts.
- [x] Error construction retains kind, safe text, grouping, optional metadata, and explicit denial defaults.
- [x] Approved optional-message runtime-default behavior implemented and tested.
- [x] Domain, mutation, authorization, adapter, HTTP-mapping, and resource-header boundaries preserved.
- [x] Fresh Domain/Application/Infrastructure unit and Web in-process regressions pass.
- [x] Final documentation, diff/encoding, scope, and staged-content checks recorded.

C2 implementation, executable acceptance, and documentation verification are complete.
C3-C5 remain open. PostgreSQL suites were not run in this checkpoint; C4 still owns the required
real adapter/database regression gate. Do not mark whole-system centralization or translated
responses complete until the relevant later checkpoints have evidence.
