# Centralized error messages C1 resource foundation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Application messages and Web error presentation |
| Authority | [Implementation plan](../../implementation/plans/centralized-error-messages-plan.md); [C0 baseline](centralized-error-messages-c0-baseline.md); current source and executable checks |
| Last reviewed | 2026-10-22 (C1 CLI build, resource integrity, and infrastructure-free regression tests executed; C2-C5 remain open) |

## Execution context

- Execution date: 2026-10-22, Asia/Saigon.
- Branch: `main`; baseline commit: `148251113cca30f965302bcf91d07473c760b7c3`.
- Initial index already contained eight staged C0 files: documentation index, C0 evidence, plan,
  and five baseline test files. C1 preserves that staging and adds no staged changes.
- Environment: Windows, PowerShell, .NET SDK `10.0.400`; Release builds target `net10.0`.
- Scope: six neutral resource/accessor pairs, the internal Application reader, direct foundation
  tests, narrow test-assembly visibility, and C1 documentation.
- No handler, validator, error factory, Identity translator, endpoint, HTTP mapper, transaction,
  audit, authorization, or dependency-registration behavior was changed.

## Delivered foundation

All 78 included C0 records now have typed resources: 77 response-message definitions and one
BHMS-owned adapter description. C0's unused-only text E61 is excluded. Resource creation is not
consumer migration; original producers still use their existing text until C2/C3.

| Resource owner | Embedded base name | Keys | C0 records |
| --- | --- | ---: | --- |
| Common | BHMS_Backend.Application.Common.Messages.CommonMessages | 3 | E01-E03 |
| Properties, hierarchy, Rooms | BHMS_Backend.Application.Properties.Messages.PropertyMessages | 29 | E04-E32 |
| Users | BHMS_Backend.Application.Users.Messages.UserMessages | 9 | E33-E41 |
| Access | BHMS_Backend.Application.Access.Messages.AccessMessages | 26 | E42-E60, E62-E68 |
| Audit | BHMS_Backend.Application.Audit.Messages.AuditMessages | 3 | E69-E71 |
| Web | BHMS_Backend.Web.Infrastructure.Messages.HttpErrorMessages | 8 | E72-E79 |

Each pair is located in the existing owning project and uses the explicit base name above.
Neutral `.resx` files are embedded by the existing SDK. No generated designer, code generator,
package, new project, localization registration, or request-language middleware was introduced.

### Access and failure behavior

- Each typed accessor caches its ResourceManager, but resolves the string on each access through
  `CultureInfo.CurrentUICulture` with standard resource fallback.
- Application's internal
  `MessageResourceReader` (historical implementation, removed by the Designer migration)
  provides required lookup and invariant composite formatting.
- Web's internal
  [HttpErrorMessages](../../../src/Web/Infrastructure/Messages/HttpErrorMessages.Designer.cs) (current generated successor)
  keeps its required lookup local. HTTP titles and existing login title/detail share this Web owner.
- Common, Properties, and Audit accessors remain internal. Users exposes only InvalidIdentityValue;
  Access exposes adapter-facing members. Other Users/Access members remain internal.
- The two existing project files add SDK `InternalsVisibleTo` entries for their owning test
  assemblies. This permits testing internal helpers/accessors without widening production API
  visibility, adding runtime services, or adding a dependency on the test projects.
- Missing/empty required messages throw a generic InvalidOperationException, without returning the
  key. Missing manifests and malformed formatting remain programming exceptions.
  Existing safe unexpected-error handling remains unchanged; no exception-to-Result bridge was added.
- No shared resource culture override or process-wide default culture is introduced. Tests restore
  their current culture/UI culture in finally blocks.

### Formatting and compatibility

Six typed methods handle existing dynamic messages:

| Accessor | Resource template | Typed arguments / baseline |
| --- | --- | --- |
| CommonMessages.NotFound | Queried object {0:D} was not found, Key: {1} | Guid id with D format, resource string; existing external method order remains resource then id |
| PropertyMessages.CodeTooLong | Code must not exceed {0} characters. | int maxLength; current limit 32 |
| PropertyMessages.NameTooLong | Name must not exceed {0} characters. | int maxLength; current limit 200 |
| PropertyMessages.AddressTooLong | Address must not exceed {0} characters. | int maxLength; current limit 500 |
| PropertyMessages.DescriptionTooLong | Description must not exceed {0} characters. | int maxLength; current limit 2000 |
| UserMessages.AccountTextRequired | A value of at most {0} characters without control characters is required. | int maxLength; current values 200, 256, 500 |

These use invariant formatting for stable IDs and ungrouped numeric limits while resource lookup
uses the UI culture. Only these composite templates go through the formatting helper.
Plain lookup preserves FluentValidation named placeholders; no validator was migrated in C1.

The public error shape, codes, optional version compatibility, English wording, and audit metadata
are untouched. In particular, the optional message parameter on ApplicationErrors.Concurrency
still has its current C0 signature/default; its planned runtime-default adjustment belongs to C2.

## Tests and coverage

Added three test files without editing staged C0 test content:

- [Application resource tests](../../../tests/Application.UnitTests/Common/Messages/MessageResourcesTests.cs):
  79 cases covering 64 fixed-message English baselines under en/vi-VN, all five Application
  manifests and typed-key correspondence, composite argument arity, both cultures for six formatted
  methods, missing/empty values, missing manifest, malformed templates, named placeholders,
  and repeated current-UI-culture lookup.
- [Infrastructure consuming-assembly tests](../../../tests/Infrastructure.UnitTests/Identity/ApplicationMessageResourceTests.cs):
  two cases resolving public Users/Access resources under en and vi-VN through the Application assembly.
- [Web resource tests](../../../tests/Web.FunctionalTests/HttpErrorMessageResourcesTests.cs):
  nine cases covering eight fixed HTTP/login messages and exact typed-key/manifest correspondence.

Fixed baselines use independent expected English text from C0. Integrity tests verify every neutral
key has a typed member, every member has a resource, values are nonempty, and formatted members
have the expected argument count. No assertion merely replaces expected text with the accessor
under test.

Existing C0 HTTP, error metadata, validation, Identity, route, and OpenAPI tests also passed.
This does not demonstrate that existing consumers use the new accessors; they deliberately do not
until C2/C3.

## Commands and results

Local execution on 2026-10-22; dependencies and the pinned tool were already available, so no
restore was needed. Test projects ran sequentially.

| Command / inspection | Result |
| --- | --- |
| Git status, branch, HEAD, staged diff inspection | Existing C0 index preserved; main at the baseline above |
| `dotnet --version` | 10.0.400 |
| `dotnet csharpier format` on the 13 new production files, three new test files, and two edited project files | Formatted 12 supported C#/project files; warned that six resx files are unsupported; no broad formatting rewrite |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore -v quiet` | Passed: 0 warnings, 0 errors; SDK built and embedded all resources |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 422; failed: 0; skipped: 0 |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 65; failed: 0; skipped: 0 |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 93; failed: 0; skipped: 0 |
| `dotnet csharpier check .` | Passed: 436 supported files; does not validate resx layout |
| Read-only Python XML/C0 comparison | Six valid XML resources, 78 unique per-owner keys, exact C0 values after documented composite-placeholder conversion; UTF-8/LF, two-space XML indentation, no trailing whitespace |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed: exit 0, no changes |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed: 79 pages, 626 local targets, 0 errors, 0 warnings |
| `git diff --check` and new-file review | Passed; C1 scope reviewed and original eight staged C0 files preserved |

Total executed cases: **580**, all passed with no skips, including **90 new C1 cases**.

The XML/C0 comparison reads the committed-source-style C0 Markdown inventory, excludes E61,
normalizes its six interpolation templates to the documented composite placeholders, and compares
the exact key/value sets against each neutral resource. It is a one-time verification, not a
committed generator, runtime dependency, or new build step. Runtime manifest resolution is proved
by the CLI-built tests, separately from the XML inspection.

## Resource editor correction — 2026-10-22

The initial C1 resources omitted the reader/writer resheaders. Although the SDK build and compiled
ResourceManager tests passed, the user's IDE editor rejected AuditMessages.resx. A direct
Windows PowerShell/.NET Framework ResXResourceReader probe reproduced the identical missing-header
error for all six resources. The original build/XML checks did not prove editor compatibility.

Added the standard reader/writer metadata to all six files, matching Microsoft's
[ResX example](https://learn.microsoft.com/en-us/dotnet/api/system.resources.resxresourcereader.useresxdatanodes?view=netframework-4.8.1):
System.Resources.ResXResourceReader / ResXResourceWriter in System.Windows.Forms, Version=4.0.0.0,
Culture=neutral, PublicKeyToken=b77a5c561934e089. These are ResX format metadata, not a new backend
Windows Forms package, target framework, or runtime code dependency.

Follow-up checks after the header correction:

| Check | Result |
| --- | --- |
| Windows PowerShell, Add-Type System.Windows.Forms, enumerate each file with ResXResourceReader | All six accepted: Common 3, Properties 29, Users 9, Access 26, Audit 3, Web 8 entries |
| Read-only XML/header and C0 key/value comparison | All standard headers present; 78 key/value pairs unchanged |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore -v quiet` | Passed: 0 warnings, 0 errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --filter 'FullyQualifiedName~MessageResourcesTests' --logger 'console;verbosity=minimal'` | Passed: 79; failed/skipped: 0 |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --filter 'FullyQualifiedName~ApplicationMessageResourceTests' --logger 'console;verbosity=minimal'` | Passed: 2; failed/skipped: 0 |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --filter 'FullyQualifiedName~HttpErrorMessageResourcesTests' --logger 'console;verbosity=minimal'` | Passed: 9; failed/skipped: 0 |

These 90 focused cases are the post-correction execution; the 580-case full-suite run above preceded
the correction and was not repeated. The IDE UI itself was not automated; the source-file reader
that reproduced its exact error now succeeds. Reopening the resource tab reloads the corrected file.

## Acceptance and remaining boundaries

- [x] Six neutral resource/accessor pairs exist in their owning projects.
- [x] SDK build embeds resources under explicit expected base names.
- [x] Every included C0 message has a typed property/method with lookup keys confined to accessors.
- [x] Shared Application reading/formatting is internal; Web keeps its lookup ownership.
- [x] CurrentUICulture lookup and neutral fallback are verified without shared mutable culture state.
- [x] Missing/empty resources and missing manifests fail as programming faults.
- [x] Typed GUID/limit formatting and placeholder integrity are verified.
- [x] FluentValidation named placeholders are preserved by plain lookup.
- [x] Fresh Application, Infrastructure, and in-process Web suites pass.
- [x] Final braces, documentation, diff, and staging-preservation checks recorded.

C1 foundation and its required verification are complete. C2-C5 remain open.
No message producer has been migrated, and the full system is not yet using centralized text.

Not executed: Domain.UnitTests (Domain unchanged), PostgreSQL Application.FunctionalTests and
Infrastructure.IntegrationTests, real login, frontend integration, CI, deployment, translation
coverage, or request-language negotiation. Resource integrity and mock/in-process regressions
do not establish database transaction, audit, race, or production acceptance.
