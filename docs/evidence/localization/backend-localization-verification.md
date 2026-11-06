# Backend localization verification

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend localization |
| Authority | [Repository instructions](../../../AGENTS.md); [localization guide](../../architecture/backend-localization.md) |
| Last reviewed | 2026-11-03 (implementation verification; final results below) |

## Baseline and scope

Started from backend `d4e1099` with a clean working tree. The approved change adds request-scoped
English/Vietnamese error presentation and six Vietnamese resource satellites. It does not change
Domain rules, migrations, persisted data shapes, public codes/field paths, or Audit display metadata.
The frontend repository was not modified. No commit or deployment was performed.

The effective SDK is `10.0.400` through the repository's allowed roll-forward policy. Existing
Microsoft `StronglyTypedResourceBuilder`/C# CodeDOM tooling regenerated Common, Users, and Web
neutral Designers. No package, custom generator, or localization service was added.

Six error catalogs contain 96 keys after additions (79 existing plus six shared validation,
seven Identity password, and four HTTP keys). The 33-key Audit display catalog remains neutral.

## Checks and results

| Check | Result |
| --- | --- |
| Release solution build, `--no-restore` | Passed; zero warnings/errors |
| Domain unit tests | 74 passed |
| Application unit tests | 454 passed |
| Infrastructure unit tests | 74 passed |
| Web functional tests | 189 passed |
| Application functional tests (PostgreSQL) | 366 passed |
| Infrastructure integration tests (PostgreSQL) | 36 passed; two explicit large-volume benchmarks not selected |
| Changed-file CSharpier check | Passed; 49 non-generated C# files checked |
| Changed-file `IDE0011` verification | Passed |
| `git diff --check` | Passed |
| Release Web publish, `--no-restore --no-build` | Passed; both Vietnamese satellites present |
| Repository-wide CSharpier check | Failed on two unchanged baseline files; see below |
| Repository documentation checker | 12 existing broken external specification links; no errors in changed/new pages |

The six full suites report **1,193 passed tests**, excluding focused reruns and explicit benchmarks.
After the final malformed-language-range hardening, the solution was rebuilt and the complete
189-test Web suite plus all five PostgreSQL localization cases passed again. The earlier complete
database suites cover the same session's persistence/application changes; no further changes were
made to those layers. TRX files and command logs are under ignored `artifacts/TestResults/localization`
and `artifacts/localization-*.log`.

Commands executed from the backend root:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --filter FullyQualifiedName~LocalizationContractTests
dotnet publish src/Web -c Release --no-restore --no-build -o artifacts/publish/localization
dotnet csharpier check .
pwsh -File scripts/Test-Documentation.ps1
git diff --check
```

Changed-file formatting used the tracked diff plus untracked C# paths with generated files excluded
by the existing CSharpier configuration. The same path list was passed to:

```powershell
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes --include <changed C# paths>
```

### Contract evidence

- Exact Vietnamese resource sets cover all 96 keys. Accessor coverage, composite syntax,
  argument indices/specifiers, direct `vi-VN` fallback, and neutral Audit labels pass.
- A source-equivalence check on all 21 modified validators confirms identical source after
  removing message callbacks, using directives, and whitespace. Tests also retain independent
  English baselines and compare failure paths/order across culture switches on existing instances.
- HTTP checks cover bounds, multiple physical values, quality ordering/exclusions, malformed
  language/quality syntax, regional fallback, ignored cookie/query preferences, and truly overlapping
  mixed-language requests across a barrier.
- Result, binding, exception, login, refresh challenge, authentication, authorization, status-page,
  and real limiter paths retain machine contracts and use selected-language text. Tests cover
  plaintext fallback, HEAD, existing/started responses, exception header restoration, cache-header
  merging, CORS, and type URI/privacy behavior.
- Identity tests cover all seven codes, registered password-validator integration, safe unknown
  descriptions, invariant setup diagnostics, account creation, password change/reset, and session
  invalidation. Real PostgreSQL tests verify Int64/decimal precision, UTC values, preserved business
  text, rejection/audit behavior, identical list ordering, and cross-language Audit cursors.
- Published `vi/BHMS_Backend.Application.resources.dll` and
  `vi/BHMS_Backend.Web.resources.dll` exist (15,872 and 5,120 bytes respectively).

### Existing repository check failures

The repository-wide CSharpier check identifies only unchanged
`src/AppHost/Program.cs` and `src/Application/Access/Auditing/AccessAuditReferenceEnricher.cs`.
They were left untouched to avoid unrelated formatting changes.

The documentation checker reports 95 pages, 746 local targets, 12 errors, and zero warnings.
All 12 errors originate in unchanged pages and refer to sibling Specifications targets:
the DEC-074 anchor, the paired-room-location amendment anchor, or the missing
`00-foundation/commit-convention.md`. No specification or historical evidence was rewritten to
hide these existing workspace issues.

## Verification boundaries

In-process Web tests use the production pipeline and a production-environment test factory without
a database. PostgreSQL suites use the existing Aspire/Docker test databases and reset fixtures;
they do not reset or migrate an application database. Publish inspection verifies packaging only.
No live frontend, external consumer, production deployment, or deployed globalization acceptance
is claimed. Startup's normal development migrations/seeding were not run against an application
database.
