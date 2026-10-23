# Centralized error messages C4 verification evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Application, Infrastructure, and Web |
| Authority | [Centralized error messages plan](../../implementation/plans/centralized-error-messages-plan.md); [testing strategy](../../development/testing-strategy.md); current source and local execution |
| Last reviewed | 2026-10-23 (Release build, all six regression suites, PostgreSQL, resource-reader, and repository checks executed) |

## Execution context

Executed locally on 2026-10-23 in the Windows backend checkout with .NET SDK 10.0.400,
Docker Engine 29.6.2, and Aspire-provisioned PostgreSQL image `postgres:17.6`.
The baseline was HEAD `148251113cca30f965302bcf91d07473c760b7c3` plus the staged C0-C3 changes.
The SHA-256 of `git diff --cached --binary` was:

```text
d31896baa5f7966c28d95fdbbd7c8471e1069c22d8c4cfb12dcadb5b64ee3992
```

This checkpoint executes the existing acceptance coverage. No production code, test assertions,
routes, packages, migrations, configuration, or public schemas were changed in C4. The existing
index was preserved. Documentation changes comprise this record, its index link, C4 plan status,
and removal of one extra blank line at EOF in the C0 evidence. Historical C0-C3 results remain intact.

The database suites used the existing [TestAppHost](../../../tests/TestAppHost/Program.cs),
[Application fixture](../../../tests/Application.FunctionalTests/FunctionalTestSetup.cs), and
[Infrastructure fixture](../../../tests/Infrastructure.IntegrationTests/Data/DatabaseConnectivityTests.cs).
These provision test PostgreSQL instances; the Application fixture resets data with Respawn while
preserving migration history. Database suites ran sequentially. Web tests were also rechecked after
both database suites finished. No existing non-test database or unrelated container was changed.

## Commands and results

The six projects used Release outputs from the successful solution build. Test commands added
`--logger 'console;verbosity=minimal'`; the two PostgreSQL commands additionally used TRX logging.

| Command / inspection | Result |
| --- | --- |
| `dotnet restore BHMS_Backend.slnx` | Passed; dependencies up to date |
| `dotnet tool restore` | Passed; CSharpier 1.3.0 and dotnet-ef 10.0.5 restored |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build` | 48 passed; 0 failed; 0 skipped |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 386 passed; 0 failed; 0 skipped |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 69 passed; 0 failed; 0 skipped |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 98 passed; 0 failed; 0 skipped; final rerun also passed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | Real PostgreSQL: 353 passed; 0 failed; 0 skipped |
| `dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build` | Real PostgreSQL: 22 passed; 0 failed; two explicit benchmarks not executed |
| Windows PowerShell / .NET Framework `ResXResourceReader` probe | All six source resources readable; all 78 entries nonempty |
| `dotnet csharpier check .` | Passed; 444 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed; exit 0, no changes |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed; 82 pages, 662 local targets, 0 errors, 0 warnings |
| `git diff --check` and `git diff HEAD --check` | Passed after the C0 EOF-only correction |
| `git diff --cached --check` | Found the pre-existing C0 EOF blank line; corrected only in the working tree to preserve the index |
| Final scope, encoding, generated-artifact, and staged-fingerprint review | Documentation-only C4 diff; existing index preserved |

**976 distinct test cases executed and passed**, including **375 PostgreSQL-backed cases**.
Repeated Web execution is counted once. The Infrastructure console summary reports 22 passed
and zero skipped, while TRX records 24 discovered cases, 22 executed, and two `NotExecuted`
explicit cases: `AuditReadBenchmark(1000000)` and `AuditReadBenchmark(10000000)`.
These are intentionally opt-in volume benchmarks, outside the C4 regression gate.

Local diagnostic artifacts are ignored and are not committed:

- `artifacts/c4-application.log` and `artifacts/c4-infrastructure.log`.
- `tests/Application.FunctionalTests/TestResults/c4-application.trx`.
- `tests/Infrastructure.IntegrationTests/TestResults/c4-infrastructure.trx`.

TRX counters and representative scenario outcomes were inspected. Raw logs and connection strings
are not copied into maintained evidence. This document records the dated results independently of
the disposable local diagnostic files.

### Resource source-reader probe

The following probe ran in Windows PowerShell, which supplies the .NET Framework RESX reader.
The Windows Forms assembly is loaded only by this development check; it is not a backend dependency.

```powershell
Add-Type -AssemblyName System.Windows.Forms
$files = Get-ChildItem src -Recurse -Filter *Messages.resx
$total = 0
foreach ($file in $files) {
    $reader = [System.Resources.ResXResourceReader]::new($file.FullName)
    try {
        foreach ($entry in $reader) {
            if ([string]::IsNullOrWhiteSpace([string]$entry.Value)) {
                throw 'Empty resource value'
            }
            $total++
        }
    } finally {
        $reader.Dispose()
    }
}
if ($files.Count -ne 6 -or $total -ne 78) {
    throw 'Unexpected resource count'
}
```

Counts: Common 3, Properties 29, Users 9, Access 26, Audit 3, Web 8. CLI-built resource
manifests/accessors are independently exercised by the passing Application, Infrastructure, and
Web resource tests. The source-reader probe covers the earlier editor-compatibility failure that
an SDK build alone would not detect. Interactive Visual Studio opening was not repeated in C4.

## Acceptance trace

| Boundary | Passing evidence and interpretation |
| --- | --- |
| Domain invariants | Domain.UnitTests; no Domain changes in the initiative diff |
| Resource integrity and formatting | [Application resources](../../../tests/Application.UnitTests/Common/Messages/MessageResourcesTests.cs) and [Web resources](../../../tests/Web.FunctionalTests/HttpErrorMessageResourcesTests.cs): embedded manifests, accessor/key correspondence, nonempty values, composite arity, GUID/limit formatting, missing-resource faults, and named FluentValidation placeholders |
| Culture and factories | [Module factories](../../../tests/Application.UnitTests/Common/Messages/ModuleErrorMessageTests.cs), [consumers](../../../tests/Application.UnitTests/Common/Messages/ApplicationMessageConsumerTests.cs), and resource fixtures: English fallback under vi-VN, omitted/null/explicit concurrency messages, field casing, kinds, and denial metadata |
| Adapter classification | [Identity presentation](../../../tests/Infrastructure.UnitTests/Identity/IdentityMessagePresentationTests.cs), existing translator suites, and [cross-assembly resources](../../../tests/Infrastructure.UnitTests/Identity/ApplicationMessageResourceTests.cs): known-code precedence, password-description forwarding, safe unknown errors, duplicates/grouping, and Infrastructure consumption |
| HTTP Results and framework paths | [Result contracts](../../../tests/Web.FunctionalTests/ResultProblemDetailsTests.cs), [Problem Details contracts](../../../tests/Web.FunctionalTests/ProblemDetailsContractTests.cs), and [presentation](../../../tests/Web.FunctionalTests/ErrorMessagePresentationTests.cs): statuses/codes/content type, framework title precedence, explicit safe details, fields, private metadata exclusion, binding/auth/unexpected paths, and generic currentVersion compatibility |
| Routes and OpenAPI | Existing Web contract tests and Application functional hierarchy, Room, Audit, Access, and Users HTTP/OpenAPI tests passed without changing expectations in C4 |
| Rollback and denied-audit atomicity | [Property transactions](../../../tests/Application.FunctionalTests/Properties/PropertyResultTransactionTests.cs), [Access persistence failures](../../../tests/Application.FunctionalTests/Infrastructure/AccessFailurePersistenceTests.cs), and [User persistence](../../../tests/Application.FunctionalTests/Infrastructure/UserMutationPersistenceTests.cs): real writes plus injected failure paths, rollback after intermediate saves, retained retry policy, and independent minimized denial outcomes |
| Real database races | Existing hierarchy/Room duplicate and stale-version races, parent closure versus child mutation, role-name constraint race, protected Owner and access revision tests passed against PostgreSQL |
| Audit reads and database adapters | Existing Audit read authorization/masking/cursor tests, PostgreSQL adapter queries, restrictive hierarchy/Room constraints and xmin, and migration apply/rollback/reapply checks passed |

Culture-changing fixtures restore `CurrentCulture`/`CurrentUICulture` in `finally`; they do not
assign process-wide default thread cultures. The checks establish neutral fallback and invariant
formatting, not translated resources or HTTP language negotiation. Existing fixed English baseline
assertions remain; they were not replaced with the same accessor under test.

Source review retained the boundaries established in C0-C3: module-owned explicit audit reasons,
neutral shared factories, authorization-before-validation, unchanged mutation execution and
provider classification, framework/Identity-owned wording exclusions, and Web-owned HTTP mapping.
The planned explicit-null concurrency fallback adjustment remains documented by C2 and covered by
factory tests; C4 introduces no additional behavior change.

## Acceptance and limitations

- [x] Fresh dependency/tool restore and warning-free Release build.
- [x] All six regression suites pass, including real PostgreSQL test-body execution.
- [x] Neutral resource fallback, format safety, adapter consumption, and source-reader compatibility.
- [x] Existing HTTP/OpenAPI, audit, authorization, rollback, and concurrency acceptance retained.
- [x] Formatting, brace, documentation, encoding, and working-tree whitespace checks pass.
- [x] Existing staged content preserved; no generated artifacts or credentials added.

C4 verification is complete. C5 remains open for owning-guide/API-contract updates and final
initiative closure. No live frontend, CI, production deployment, large-volume performance,
translated-response, or request-language negotiation acceptance is claimed. PostgreSQL results
prove this local test environment and the exercised scenarios, not a production rollout.
