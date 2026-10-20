# Shared mutation C5 acceptance evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Application / shared mutation execution |
| Authority | [Accepted decision](../../implementation/decisions/shared-mutation-execution.md); [completed checklist](../../archive/plans/shared-mutation-execution-plan.md) |
| Last reviewed | 2026-10-20 (C5 execution; dated observations below) |

## Baseline and execution

Execution date: 2026-10-20, Windows, .NET 10, Docker Server 29.6.2 and disposable Aspire PostgreSQL.
The working tree contains the staged C1–C3 implementation plus C4 compatibility/guidance changes.
C5 adds acceptance documentation and archives the completed plan; no production code or test
behavior changed in this phase. The Git index tree remained
`f6388b74ae2a3d0fccd1e860aa12301af2334619` throughout this run.

The solution was built once and the five required test projects ran sequentially. Each test
command below also used `--logger "trx;LogFileName=<project>.trx"` and
`--results-directory artifacts/test-results/shared-mutation-c5`. Local ignored TRX files record
executed test bodies; they are not committed contracts. Counts were checked against TRX counters.

| Command | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 334 passed, zero failed; includes 46 shared executor cases |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build` | 57 passed, zero failed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 70 passed, zero failed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | 237 passed, zero failed; real PostgreSQL bodies executed |
| `dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build` | 13 passed, zero failed; real PostgreSQL bodies executed; two explicit benchmarks excluded |
| `dotnet csharpier check .` | Passed; 385 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed; 70 pages, 487 local targets, zero errors/warnings |
| `pwsh -File scripts/Test-Documentation.Tests.ps1` | Passed; 25 read-only validator fixture cases |
| `git diff --check` and `git diff --cached --check` | Passed |

The first four suites executed every discovered case. Infrastructure integration discovered 15
cases and executed 13: `AuditReadBenchmark(1000000)` and `AuditReadBenchmark(10000000)` are explicitly
opt-in and were not run. The console's summary reports 13 passed and zero skipped, while TRX
records 15 total and 13 executed. Those benchmarks are outside mutation acceptance.

## Acceptance map

| C5 requirement | Executed evidence |
| --- | --- |
| Failure cannot perform final save/commit; cleanup is ordered and denial occurs once | `MutationExecutorTests` covers returned failures, rollback/dispose/clear, matching required denial, and exactly-once disposal; `PropertyResultTransactionTests` verifies rejection after real intermediate saves |
| Fresh attempts, stable IDs/workflow, fixed limits and neutral exhaustion | Shared executor and `UserAccountHandlerTests` cover rebuilt attempts/authorization/locks; `UserMutationPersistenceTests` and `AccessFailurePersistenceTests` verify stable creation IDs, real-save rollback, one/three attempt policies, and no technical denial |
| Explicit stale and recognized duplicate versus raw EF/Identity conflicts | `SharedPropertyMutationTests`, `AccessOutcomeContractTests`, `UserAccountTests`, Identity/Role translator unit tests, classifier unit tests, and persistence failure tests |
| Cancellation, cleanup, audit-contract/denied-write, and post-commit faults cannot replay | Shared executor cases cover work/save/commit cancellation, cancellation after commit, rollback/dispose/clear faults, missing/mismatched denials, audit-contract faults, classifier/translator faults, and failed/throwing completion; `RequiredDenialFailureShouldPropagateEvenWhenItLooksRetryable` verifies the database path |
| Unknown constraints/provider failures and uncertain commits remain exceptional | `UnknownFailureIncludingAnUncertainCommitShouldEscapeWithoutReplay`, `UnknownConstraintAndInvalidTranslationShouldNotBecomeBusinessRejections`, named-constraint classifier tests, and unknown-fault persistence cases |
| No conflict enrichment read or mutation version disclosure | `PropertyResultTransactionTests` uses a context that rejects reads after cleanup; unit and HTTP mutation assertions require absent versions; source review finds CurrentVersion only in shared representation/factory and conditional Web serialization |
| HTTP compatibility, private metadata, authentication and schema boundaries | Full Web suite, including generic optional/absent version serialization, composition, authentication, safe exception responses, and OpenAPI; Application HTTP mutation tests |
| Intermediate Identity writes and success audits roll back atomically | `UserMutationPersistenceTests`, `AccessFailurePersistenceTests`, `AuditFoundationTests`, `AuditContractTests`, and account/delegation required-audit failure cases |
| Denials persist once with stable reasons and minimized metadata | `PropertyResultTransactionTests`, `SharedPropertyMutationTests`, `AccessOutcomeContractTests`, `UserAccountTests`, and the real role-name constraint race |
| Duplicate races, stale no-ops, lifecycle conflicts and revoked scope | `CreatePropertyTests`, `RealRoleNameConstraintRaceShouldReturnOneDuplicateAndOneSuccessWithOneDenial`, `HierarchyConcurrencyTests`, stale-no-op tests, `PropertyScopeAndLifecycleTests`, and the two role-revocation serialization tests in `PropertyDelegationContractTests` |
| Expected input revisions and committed response versions | `SharedPropertyMutationTests`, `UserMutationPersistenceTests`, `AccessOutcomeContractTests`, and account/delegation HTTP revision tests |
| Ordered locks, protected/last Owner and access invalidation | `RetriedAttemptsShouldReacquireLocksAndReauthorizeTheActor`, `ConcurrentOwnerDemotionsShouldKeepOneProtectedOwner`, `ConcurrentDeactivationShouldKeepOneActiveOwner`, and Property delegation/invalidation tests |
| Real adapter, constraints and migration compatibility | Full Infrastructure integration suite covers connectivity, migration apply/rollback/reapply, hierarchy storage, audit reads/index recovery and account migration compatibility |

Serialization/deadlock persistence probes inject recognized SQLSTATE failures after actual database
saves. They prove rollback and profile behavior; they do not measure production deadlock incidence.
Real duplicate, hierarchy and authorization races provide separate evidence for their own scenarios.
Unknown commit outcomes are tested through fault injection, not a live network partition.

## Final review and boundaries

The review covered executor failure boundaries, module coordinators, all nine hierarchy mutations,
Identity translation, test coverage and maintained guidance against the accepted decision. No
unresolved decision or required C5 blocker remains. The diff introduces no endpoint, transport
schema, Domain change, database model/migration, package, secret, or generated contract snapshot.
Existing expected revisions, successful versions, authorization ordering, audit masking and
protected Owner rules remain effective. Only agreed conflict/audit policy changes from C1–C3 apply.

C1–C5 backend mutation delivery is complete. The completed plan is archived with links updated;
previous evidence retains its dated limitations. Room/future-module and unrelated Stage 2 release
rows remain open. Domain unit tests were not rerun because Domain is unchanged. Large-volume
benchmarks, frontend/live integration, production deployment and production-load validation are
not claimed by this acceptance record. Changes remain uncommitted and pre-existing staging is
preserved.
