# Centralized error messages C3 adapter and Web migration evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Identity and Access adapters; Web error presentation |
| Authority | [Implementation plan](../../implementation/plans/centralized-error-messages-plan.md); [C0 inventory](centralized-error-messages-c0-baseline.md); [C2 evidence](centralized-error-messages-c2-evidence.md); [API error contract](../../integration/api-error-contract.md) |
| Last reviewed | 2026-10-23 (C3 source migration and infrastructure-free regression checks; C4/C5 remain open) |

## Execution context

- Execution date: 2026-10-23, Asia/Saigon.
- Branch: `main`; baseline commit: `148251113cca30f965302bcf91d07473c760b7c3`.
- Existing C0-C2 work was already staged at entry. C3 preserves that index and makes its own
  working-tree edits; no staging, reset, amend, or commit was performed.
- Initial staged-diff SHA-256:
  `6089cfed118d8345519c84fabd52dcc41119affc56acbabb3914e7987551aba5`.
- Environment: Windows, PowerShell, .NET SDK 10.0.400, Release assemblies targeting net10.0.
- Scope: nine existing message-producing files, two new test classes, and checkpoint documentation.
  No Application/Domain implementation, resource values/headers, project, package, schema,
  migration, registration, or production authentication behavior changed.

## Delivered migration

C3 covers **29 C0 definition records**, including E48 shared with C2. Together C2 and C3 route all
78 included C0 definitions through typed accessors or module factories. E61 remains the intentionally
unused-only exclusion. This describes producer migration, not C4 database acceptance or C5 closure.

| Source area | Change |
| --- | --- |
| IdentityOutcomeTranslator | Unknown error descriptions use UserMessages.InvalidIdentityValue |
| RoleOutcomeTranslator | Protected Owner uses the C2 semantic factory; invalid-role fallback uses AccessMessages.InvalidRoleName |
| ProtectedRoleValidator | BHMS-owned IdentityError description uses AccessMessages.ProtectedOwnerRoleChange |
| AccessService.AccountCreation | Onboarding messages use AccessMessages |
| AccessService.Assignments | Assignment, grant, role, membership, and stale-access messages use AccessMessages |
| AccessService.Reset | Existing reset rejection uses AccessMessages |
| AccessService.Roles | Role validation, stale-role, affected-member, capability, and search messages use AccessMessages |
| ApiProblemDetailsDefaults | Six existing title definitions use Web resources; codes/RFC links/framework fallback remain unchanged |
| Users.Login | Existing explicit failed-login title/detail use Web resources |

### Preserved semantics

- Identity duplicate-code precedence, concurrency handling, protected-Owner classification,
  Password-prefixed description forwarding, PasswordMismatch's currentPassword key, exact field
  grouping, and existing duplicate messages are unchanged.
- Unknown Identity descriptions remain sanitized. Password errors and unknown errors still choose
  their explicit existing credential/identity reasons; classification is not inferred from wording.
- Access field keys and all branch-specific reasons are preserved. Equal eligible-grant wording
  still has distinct UnknownCapability and ProtectedOwner reasons at its existing guards.
- User-access and role-changed strings remain intermediate guard messages. The existing Access
  coordinator still replaces explicit stale errors with the marked neutral conflict. No retry,
  rollback, version recovery, audit, or concurrency behavior was refactored.
- ApiProblemDetailsDefaults retains `Title ??=`, `Type ??=`, existing-code TryAdd, trace
  correlation, and status precedence. Framework titles populated before customization still win.
  Unknown statuses retain ReasonPhrases/about:blank/http_error.
- Login keeps the explicit title `Authentication failed`, safe detail, 401 status and stable
  authentication_required code. The endpoint's sign-in, two-factor, success, and rate-limit logic
  is unchanged; only its two display expressions were replaced.
- Exception handling, request binding, bearer challenge/forbid, status-code middleware, and Result
  mapping stay on their existing paths. No new endpoint, language negotiation, or public field exists.

## Definition ledger

C0 remains the authority for baseline English text, fields, kinds, reasons, and original sources.
This table records C3's active replacement without rewriting earlier historical evidence.

| C0 ID | C3 replacement | Boundary note |
| --- | --- | --- |
| E41 | `UserMessages.InvalidIdentityValue` | Only unknown descriptions replaced; password descriptions forwarded |
| E48 | `AccessErrors.ProtectedOwnerInvariant()` | Shared C2 factory now used by role translator |
| E49 | `AccessMessages.OnboardingAssignmentsEmpty` | Same guard, field, kind, and explicit audit reason |
| E50 | `AccessMessages.OnboardingScopeRequired` | Same guard, field, kind, and explicit audit reason |
| E51 | `AccessMessages.OwnerAssignmentsForbidden` | Same guard, field, kind, and explicit audit reason |
| E52 | `AccessMessages.ReadableAssignmentRequired` | Same guard, field, kind, and explicit audit reason |
| E53 | `AccessMessages.RemovedMembershipGrants` | Same guard, field, kind, and explicit audit reason |
| E54 | `AccessMessages.UserAccessChanged` | Intermediate stale text; coordinator still normalizes it |
| E55 | `AccessMessages.AssignedPropertyActive` | Same guard, field, kind, and explicit audit reason |
| E56 | `AccessMessages.AssignableRoleRequired` | Same guard, field, kind, and explicit audit reason |
| E57 | `AccessMessages.EligibleGrantRequired` | Same guard, field, kind, and explicit audit reason |
| E58 | `AccessMessages.OperationalOwnerCapabilities` | Same guard, field, kind, and explicit audit reason |
| E59 | `AccessMessages.MembershipReadRequired` | Same guard, field, kind, and explicit audit reason |
| E60 | `AccessMessages.KnownCapabilityRequired` | Active guard migrated; public constant retained |
| E62 | `AccessMessages.ResetOwnerRequired` | Same guard, field, kind, and explicit audit reason |
| E63 | `AccessMessages.RoleNameRequired` | Same guard, field, kind, and explicit audit reason |
| E64 | `AccessMessages.RoleChanged` | Intermediate stale text; coordinator still normalizes it |
| E65 | `AccessMessages.RoleMembersReadable` | Same guard, field, kind, and explicit audit reason |
| E66 | `AccessMessages.SearchTooLong` | Same guard, field, kind, and explicit audit reason |
| E67 | `AccessMessages.InvalidRoleName` | Same guard, field, kind, and explicit audit reason |
| E68 | `AccessMessages.ProtectedOwnerRoleChange` | Adapter description; translator still replaces it |
| E72 | `HttpErrorMessages.ValidationTitle` | Web title/detail extraction; mapping and precedence retained |
| E73 | `HttpErrorMessages.AuthenticationRequiredTitle` | Web title/detail extraction; mapping and precedence retained |
| E74 | `HttpErrorMessages.ForbiddenTitle` | Web title/detail extraction; mapping and precedence retained |
| E75 | `HttpErrorMessages.NotFoundTitle` | Web title/detail extraction; mapping and precedence retained |
| E76 | `HttpErrorMessages.ConflictTitle` | Web title/detail extraction; mapping and precedence retained |
| E77 | `HttpErrorMessages.UnexpectedTitle` | Web title/detail extraction; mapping and precedence retained |
| E78 | `HttpErrorMessages.LoginFailedTitle` | Web title/detail extraction; mapping and precedence retained |
| E79 | `HttpErrorMessages.InvalidLoginCredentials` | Web title/detail extraction; mapping and precedence retained |

### Compatibility constants and intentional exclusions

The final C0-literal scan of Application, Infrastructure Identity, and Web found only four retained
public const declarations outside the message areas:

| Declaration | Treatment |
| --- | --- |
| UserAccountPolicy.LastActiveOwnerError | Retained by C2; active guard uses UserAccountErrors.LastActiveOwner |
| AccessService.LastActiveOwnerError | Already unused at C0; retained |
| AccessService.GrantBeyondActorError | Already unused at C0; retained |
| AccessService.UnknownCapabilityError | Active role guard now uses KnownCapabilityRequired; const retained for public C# compatibility |

No production references remain to these constants outside their declarations. This avoids removing
or changing the compile-time behavior of public C# members. They are not active response producers.

Retain the other C0 exclusions: Domain/programming and infrastructure invariant diagnostics,
startup configuration/logging, provider codes/SQL/constraint names, business and audit values,
OpenAPI descriptions, operational health status text, FluentValidation built-in defaults,
Identity password descriptions, and framework ReasonPhrases. No full localization claim is made.

## Tests and review

Added **14 cases**:

- [IdentityMessagePresentationTests](../../../tests/Infrastructure.UnitTests/Identity/IdentityMessagePresentationTests.cs): four cases covering en/vi-VN fallback, mixed PasswordMismatch
  and unknown errors, forwarding versus sanitization, exact keys, duplicate field messages, and
  existing credential/null audit metadata.
- [ErrorMessagePresentationTests](../../../tests/Web.FunctionalTests/ErrorMessagePresentationTests.cs): seven status/title/code/type fallback cases, one existing-field
  precedence case, and two failed-login endpoint cases.
- The login tests exercise the actual /api/v1/users/login route through the in-process production
  HTTP pipeline with a rejecting SignInManager test double. No actual credentials, account lookup,
  SQL query, successful authentication, or live database/login behavior is verified.
- Test culture changes are scoped and restored; en/vi-VN checks establish neutral English fallback,
  not translation or Accept-Language negotiation.

Existing mixed-code translator tests, Application factories, resources, safe exception/binding
responses, bearer authentication, typed Result title precedence, route, and OpenAPI tests also pass.

A read-only normalization expanded the reused protected-Owner factory and typed expressions back
to the exact staged originals, restored the named capability constant at its prior guard, and
ignored imports/layout. All **nine producer files matched**, with no predicate/ordering/policy
difference beyond message routing. This is a focused source review aid, not a replacement for
provider/database tests.

## Commands and results

Executed locally on 2026-10-23. Existing dependency/tool assets were available; no restore was needed.
Changed files were formatted before the successful build; suites ran sequentially.

| Command / inspection | Result |
| --- | --- |
| Git status, HEAD, staged/unstaged review | Existing staged C0-C2 work preserved; fingerprint above |
| `dotnet csharpier format` on nine producers and two new tests | Formatted 11 files; no broad rewrite |
| Initial Release build | Test-only ambiguous SignInResult reference; resolved with an explicit Identity alias |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore -v quiet` after alias correction | Passed: 0 warnings, 0 errors |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 98; failed: 0; skipped: 0 |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 69; failed: 0; skipped: 0 |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 386; failed: 0; skipped: 0 |
| `dotnet csharpier check .` | Passed: 444 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed: exit 0, no changes |
| Producer normalization / C0-literal scan | Nine matching producers; only the four compatibility constants remain |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed: 81 pages, 642 local targets, 0 errors, 0 warnings |
| `git diff --check`, new-file encoding, scope, and staged fingerprint review | Passed; nine production producers, two edited docs, three new files; original staged fingerprint unchanged |

Total fresh execution: **553 cases**, all passed with no skips. This total covers the three named
projects; Domain.UnitTests was not rerun in C3 because Domain is unchanged. Do not add historical
C2 counts to this execution or infer a missing/skipped test from differences in suite selection.

## Acceptance and limits

- [x] Identity user/role translation and BHMS-owned protected-role description reconciled.
- [x] All Access adapter partials reviewed; active messages use Application-owned accessors/factories.
- [x] Generic HTTP and explicit login messages use Web-owned resources.
- [x] Known-code precedence, safe unknown descriptions, password forwarding, grouping, and audit policy preserved.
- [x] Status/code/type/title/detail precedence and framework fallback verified.
- [x] Existing transaction/provider, auth, binding, and HTTP mapping boundaries unchanged.
- [x] Remaining literals classified as compatibility declarations, diagnostics, protocol, or framework exclusions.
- [x] Fresh Application/Infrastructure unit and in-process Web suites pass.
- [x] Final documentation, braces, diff/encoding, scope, and staged-content checks recorded.

C3 implementation, executable acceptance, and documentation verification are complete.
C4/C5 remain open, including real PostgreSQL workflows/rollback/audit/concurrency regressions and
final owning-guide/evidence closure. No live frontend, CI, production deployment, successful login,
performance, or translated-response verification is implied.
