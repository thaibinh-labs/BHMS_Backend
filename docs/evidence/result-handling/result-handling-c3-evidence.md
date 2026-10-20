# C3 — Users and Identity evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

- **Date:** 2026-10-19
- **Scope:** C3 of the [result-handling checklist](../../archive/plans/result-handling-refactor-plan.md).
- **Authority:** MG-06, DEC-074, [account management](../../integration/users/user-account-management.md), and the
  approved [C0 compatibility record](result-handling-c0-baseline.md).

## Implemented boundaries

- All six account handlers and their requests use typed outcomes. Five return
  `Result<UserAccountDto>`; self-password change returns completion `Result`.
- `IIdentityService` mutations and `IUserAccountStore.UpdateAsync` return `Result`. Nullable
  snapshots, username lookup, ordered locks, predicates, and tracker reset retain their meaning.
- `IdentityOutcomeTranslator` translates recognized provider codes into explicit duplicate-login,
  concurrency, credential, or other Identity errors. Controlled field keys/messages are preserved;
  other provider descriptions are withheld. `UserAccountErrors` and policy guards own their
  explicit denial metadata. The exception wrapper and field-name audit inference are removed.
- `UserAccountMutationRunner` checks authorization and callback outcomes before final save/commit.
  Failed outcomes roll back, dispose, and clear tracking before one required independent denial.
  Errors without denial metadata produce no denial. Cleanup/denied-write faults propagate without
  retry or reclassification.
- Serializable transactions, ordered actor/target locks, three complete serialization/deadlock
  attempts, stable generated account IDs, opaque revisions, no-op status behavior, protected Owner
  rules, password whitespace, security stamps, session invalidation, and existing audit factories
  remain in their original boundaries. Exhausted retries and unexpected faults remain exceptions.
- Web owns separate account inputs, nested profile/credential/access/assignment contracts, and
  `UserAccountResponse`. Existing AutoMapper registration discovers `UserAccountMappingProfile`.
  Null inputs/collections remain available to Application validation; mapping performs no password
  normalization. Seven HTTP operations consume Results and retain their success statuses/Locations.
- The schema selector is now `ApiSchemaAliases`, preserving Property aliases and adding the nine
  account/input/assignment aliases required by C0. No public fields, routes, permissions, database
  model, migration, package, or retry policy changed.
- The Application test client returns Results; handler, authorization, race, and rejection tests
  inspect outcomes directly. Access administration still uses its legacy port and classifications.
  `UserAccountAccessCompatibility` temporarily converts expected onboarding/document-read failures
  at the Users boundary and owns no audit/transaction. Remove it with C4's Access migration.

## Focused acceptance evidence

| Requirement | Evidence |
| --- | --- |
| A failed Result cannot commit | `UserAccountHandlerTests.ReturnedFailureShouldNeverSaveOrCommitAndAuditOnlyItsExplicitReason` checks failure completion, rollback/reset, no final save/commit, and optional explicit denial |
| Denied-write faults cannot become ordinary failures/retries | Unit injection recognized by the serialization classifier still escapes unchanged, with one transaction and no final save |
| Cancellation propagates | Runner unit test checks the canceled task, original token, rollback/reset, and no denied event |
| Adapter failure stops orchestration | Failed store revision result prevents credential mutation, success audit, and final save |
| Explicit Identity reasons | Eight translator cases cover duplicate codes, concurrency, success, password keys/messages, and unknown errors on both profile and credential-looking fields |
| Malformed transport inputs remain malformed | Four Web mapping cases cover missing nested objects, null assignments, null assignment items, credential whitespace, nullable historical metadata, and separate assignment responses |
| Intermediate-save Result rollback | Two PostgreSQL cases perform revision update, actual password reset, success-audit staging, and a database save before returning a concurrency failure; password hash, stamp, revision, and success audits roll back |
| Required denial failure after intermediate saves | The same PostgreSQL fixture injects independent denied-write failure and verifies rollback, propagation, an empty tracker, no remaining transaction, and zero writes from a subsequent save |
| Existing account behavior | All account/Identity HTTP, delegate boundaries, stale/no-op revisions, readable reactivation, normalized duplicate races, account/access races, credential/session invalidation, malformed-input no-write/no-denial, privacy, and success-audit rollback cases pass |
| Retry identity and exhaustion | Existing unit tests retain one generated account ID across retry, tracker reset, three exhausted attempts, and no misleading denial for exhaustion |

The first database run identified one remaining test expecting a legacy exception from the updated
account client; it now asserts the returned Forbidden outcome. A new cancellation test initially
asserted exception object identity through Shouldly's task wrapper; it now directly awaits the task
and verifies cancellation/token semantics. Both issues were resolved before the final run.

## Final verification

Release build:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
```

Result: **zero warnings and zero errors**. The six suites ran sequentially after that build, using:

```powershell
dotnet test tests/<project> -c Release --no-build --no-restore `
  --logger 'trx;LogFileName=<suite>.trx' `
  --results-directory artifacts/test-results/result-handling-c3
```

| Project | Passed | Boundary |
| --- | ---: | --- |
| Domain.UnitTests | 28 | Infrastructure-free |
| Application.UnitTests | 263 | Infrastructure-free |
| Infrastructure.UnitTests | 45 | Infrastructure-free |
| Web.FunctionalTests | 56 | In-process HTTP/mapping/OpenAPI; no database |
| Application.FunctionalTests | 159 | Real PostgreSQL via Aspire/Docker |
| Infrastructure.IntegrationTests | 13 | Real PostgreSQL adapters/migrations |
| **Total** | **564** | **392 infrastructure-free + 172 PostgreSQL** |

The two explicit audit scale benchmarks are outside this ordinary integration run; no benchmark or
performance improvement is claimed. Existing migration tests passed; no EF pending-model command
or deployment to a developer/production database is claimed.

Contract capture:

```powershell
./scripts/capture-result-contract-baseline.ps1 -OutputPath artifacts/contract-baselines/c3-openapi.json
```

The captured document preserves **35 paths, 46 operations, and 52 schemas** and is byte-for-byte
identical to C0, including schema identifiers, request fields/nullability, response metadata,
descriptions, and operation identifiers:

```text
SHA256 7A2D37086D617C0AE03937242784661F11CA363F6C08FD422AC8560545DCBAFB
```

The existing in-process C0 snapshot comparison also passes. Logs, TRX files, and regenerated JSON
remain under ignored `artifacts/`. Scoped whitespace formatting and `git diff --check` pass.
No generated, migration, model-snapshot, or secret file was added to the change.

## Remaining work

C4 and C5 remain pending, including Access's approved classification corrections, Audit read
adoption, typed pre-handler authorization/validation, and compatibility removal. No live frontend,
deployment, performance, or external-license acceptance is claimed. Existing staged C0–C2 work
was preserved; C3 was neither staged nor committed.
