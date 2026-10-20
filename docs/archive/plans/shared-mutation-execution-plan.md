# Shared mutation execution — implementation checklist

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Backend engineering / Application mutation execution |
| Authority | [Repository instructions](../../../AGENTS.md); agreed handler consolidation and no-currentVersion scope; [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration); [User, permission and audit specification](../../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md) |
| Last reviewed | 2026-10-20 (C1–C5 completed; acceptance in C5 evidence) |

## 1. Outcome and boundaries

Centralize repeated mutation mechanics across the nine Property/Building/Floor commands,
the Users mutation runner, and direct Access mutations. Keep resource authorization,
relationships, domain rules, and audit snapshots visible in their owning modules.

The shared error factory already exists. This plan concerns mutation execution and the
explicit policy changes below; it does not repeat that earlier refactor.

**Do not create a Concurrency Resolver or perform post-rollback resource reads to enrich
conflict responses.** All mutation concurrency errors omit `currentVersion`.
Client-supplied revisions, optimistic concurrency enforcement, and successful response
versions remain intact. Clients reload resources before deliberately retrying a stale write.

Preserve the existing MediatR authorization-before-validation order and direct Access ports.
Do not introduce a base handler, generic repository, new Result hierarchy, global transaction
behavior, database migration, endpoint, or query-handler framework. Room and future modules
are outside scope. Preserve unrelated work and staging.

This completed checklist retains the agreed implementation design. Current guidance describes
the delivered behavior; dated C1–C5 evidence below establishes verification and its limits.

## 2. Agreed target policy

| Condition | Target behavior | Denied audit |
| --- | --- | --- |
| Serialization/deadlock | Properties: one attempt; Users/Access: three total attempts | None for intermediate technical failures |
| Transient attempts exhausted | 409 `concurrency_conflict` | None |
| Explicit stale client revision | Immediate 409 `concurrency_conflict`; never replay | Exactly one |
| Raw EF or Identity concurrency failure | Immediate 409 `concurrency_conflict`; never retry | None |
| Recognized duplicate business key | 409 `duplicate_resource` | Exactly one for a registered sensitive mutation |
| Authorization, lifecycle, credential, assignment rejection | Existing semantic error and explicit business reason | Exactly one where required |
| Malformed input or read rejection | Existing validation/read behavior | No new denial |
| Cancellation, unknown provider/constraint, cleanup or audit fault | Propagate to existing cancellation/safe exception handling | No fabricated denial |
| Connection failure with uncertain commit outcome | Propagate; never replay or report an ordinary conflict | None |

All concurrency failures use the safe message:
`The resource changed concurrently. Reload and retry.`
No concurrency response obtains or includes `currentVersion`.

Preserve initial missing/out-of-scope checks and non-disclosing 404 responses. Once a database
concurrency failure occurs, return 409 without a recovery lookup; do not reclassify it as 404.
Explicit stale denials use the authorized context captured during that attempt, without
reloading resource state after rollback.

Preserve existing business denial reasons and add these Property/hierarchy reasons:

| Resource | Duplicate code | Explicit stale revision |
| --- | --- | --- |
| Property | `property.duplicate_code` | `property.concurrency_conflict` |
| Building | `building.duplicate_code` | `building.concurrency_conflict` |
| Floor | `floor.duplicate_code` | `floor.concurrency_conflict` |

Historical events and reason strings are not rewritten. Denials contain only existing
allowlisted actor, operation, resource, Property, workflow, and reason metadata; never copy
request bodies, credentials, safe error messages, or submitted business reasons into them.

Intentional changes from the current implementation are Users exhaustion becoming 409,
Access no longer retrying/auditing technical concurrency, Property/hierarchy duplicate and
explicit-stale denial events, and omission of mutation `currentVersion` values.

## 3. Shared design

The [accepted technical decision](../../implementation/decisions/shared-mutation-execution.md) records the
C1 interfaces, failure boundaries, and staged compatibility.

Add a scoped `MutationExecutor` under `Application/Common/Persistence`, using the existing
context, transaction, classifier, audit, and Result contracts:

```csharp
Task<TOutcome> ExecuteAsync<TState, TOutcome>(
    MutationExecution<TState, TOutcome> execution,
    CancellationToken cancellationToken)
    where TOutcome : IApplicationResult<TOutcome>;
```

`MutationExecution` supplies a fixed Properties, Users, or Access attempt profile and named
callbacks for executing one attempt (`Result<TState>`), building the successful outcome
after commit, translating recognized named constraints, and preparing an optional denial.
There is no conflict-resolution callback or configuration-driven retry engine.

A fresh `MutationAttempt` holds authorized audit context for each attempt and provides a
typed explicit-stale rejection helper. Distinguish business rejection from technical
concurrency by execution origin, never English messages or the public error category alone.
The executor must not depend on `IAccessService`, avoiding a cycle through Access.

The shared lifecycle is begin Serializable transaction → execute module work → save/commit
on success → construct successful outcome. Rejection/failure completes rollback, disposal,
and tracking reset before an independent denial or another permitted attempt. Success
mapping occurs after commit so generated versions are current.

Keep cleanup, denied writing, and post-commit projection outside retryable execution. Use a
non-canceled cleanup token for rollback; forward the caller token to normal work and denied
writing. Dispose each transaction exactly once. Preserve the provider adapter's handling
of an already-aborted Serializable COMMIT. Cleanup/denial faults escape without replay or
being mistaken for mutation failures.

## 4. Checkpoints

### C1 — Shared lifecycle and policy foundation

- [x] Inspect current source, tests, working tree, and affected contract consumers before edits.
- [x] Record the agreed target policy in an accepted backend technical decision and index it.
- [x] Add `MutationExecutor`, `MutationExecution`, fixed attempt profiles, and per-attempt context.
- [x] Implement success-only save/commit, deferred success projection, and typed stale rejection.
- [x] Implement rollback → dispose → clear tracking, exactly-once disposal, and denial completion.
- [x] Keep transient retry handling separate from explicit rejection, raw concurrency, and uncertain commit outcomes.
- [x] Add recursive optimistic-concurrency detection to `IDatabaseExceptionClassifier` in Infrastructure.
- [x] Reuse existing serialization, deadlock, and named-constraint classification; translate only known constraints.
- [x] Register scoped execution services without an Access dependency or nested transaction ownership.
- [x] Add focused lifecycle unit tests before migrating consumers.

Acceptance: failed Results never commit; technical handling cannot replay cleanup, a denial,
or post-commit mapping; the selected module profile alone determines the attempt limit.

### C2 — Property and hierarchy commands

- [x] Migrate Property create, update, and lifecycle commands to shared execution.
- [x] Migrate Building create, update, and lifecycle commands to shared execution.
- [x] Migrate Floor create, update, and lifecycle commands to shared execution.
- [x] Extract repeated hierarchy authorization and parent loading into a module helper; preserve authoritative parent relationships.
- [x] Keep capability, active-parent, descendant, lifecycle, and domain decisions explicit in module code.
- [x] Add an explicit Property lifecycle revision comparison before mutating state.
- [x] Preserve stale checks for no-op submissions and stage success audits inside the business transaction.
- [x] Remove local rejection/concurrency execution functions and all post-rollback version/scope recovery queries.
- [x] Construct successful DTOs after save/commit; retain their persisted version fields.
- [x] Add the six reason constants and produce one denial for duplicate business keys and explicit stale revisions.
- [x] Use captured authorized context for denials; do not add a resource recovery reader.
- [x] Remove `PropertyMutationRejection`, `HierarchyDenial`, and `PropertyErrors` after their last consumers migrate.
- [x] Update Property/hierarchy regression tests for version omission, 409 behavior, and new denial ownership.

Acceptance: all nine commands use the shared lifecycle, keep one attempt, omit conflict
versions, and preserve scope/domain rules and successful response versions.

### C3 — Users, Identity, and Access

- [x] Retain `UserAccountMutationRunner` as a thin coordinator for ordered locks and account authorization.
- [x] Delegate Users transaction, cleanup, retry, and denial mechanics to the executor.
- [x] Retain Access `ChangeAsync` as a thin coordinator for management authorization and existing direct-port signatures.
- [x] Delegate Access mechanics to the executor and remove duplicate PostgreSQL exception walkers.
- [x] Keep three total serialization/deadlock attempts for Users/Access; return neutral 409 on exhaustion.
- [x] Stop retrying raw EF concurrency failures in Access; do not audit technical concurrency.
- [x] Simplify `UserAccountErrors.Concurrency` to take no version and retain its explicit business denial reason.
- [x] Update account guards/stores to omit versions from stale errors while still checking expected revisions.
- [x] Translate Identity `ConcurrencyFailure` to the neutral shared error without a denial reason.
- [x] Preserve other Identity classification, safe description handling, credentials, and semantic business reasons.
- [x] Keep ordered locks, protected/last-Owner checks, invalidation, and intermediate onboarding failure checks.
- [x] Generate creation IDs/workflow references once per operation; rebuild entities, actor context, and reads inside each attempt.
- [x] Verify DI resolves the executor, Users coordinator, Access adapter, context, and audit writer without a cycle.
- [x] Update affected test doubles and Users/Access regression tests.

Acceptance: both coordinators retain module policy but own no duplicate transaction/retry
loop. Intermediate Identity saves remain inside the outer transaction and roll back on failure.

### C4 — Compatibility, contracts, and current guidance

- [x] Keep optional `ApplicationError.CurrentVersion`, the shared factory parameter, and Web serialization support for compatibility.
- [x] Confirm production mutation paths no longer populate `currentVersion`.
- [x] Preserve generic constructor/serialization tests; replace mutation-specific version expectations with absence assertions.
- [x] Update result-handling, API error, account, Access, Property/hierarchy, and audit guidance together.
- [x] Document intentional response/audit changes and frontend reload expectations; retain input and success versions.
- [x] Link the accepted decision, active plan, and eventual evidence from the documentation index.
- [x] Update applicable executable traceability without closing unrelated Room or future-module acceptance.
- [x] Remove obsolete references and review the diff for scope, secrets, generated artifacts, and staging preservation.

Acceptance: current guidance matches the delivered behavior; historical evidence stays
historical, and shared compatibility support is not confused with emitted mutation metadata.

### C5 — Verification and acceptance evidence

- [x] Unit: failed Results never perform final save/commit, including failures after intermediate saves.
- [x] Unit: rollback/dispose/clear ordering, exactly-once disposal, and exactly-once required denial.
- [x] Unit: attempt limits, fresh state, stable creation IDs/workflow references, and neutral exhaustion.
- [x] Unit: explicit stale and known duplicate denials versus unaudited raw EF/Identity concurrency.
- [x] Unit: cancellation, cleanup, denied-write, audit-contract, and post-commit projection faults never trigger retries.
- [x] Unit: unknown constraints/provider faults and uncertain commit outcomes never become ordinary conflicts.
- [x] Unit: conflict paths perform no post-rollback resource enrichment query and expose no version.
- [x] Web: unchanged status/code/content-type/security boundaries, absent mutation `currentVersion`, and retained generic optional serialization.
- [x] PostgreSQL: intermediate Identity saves and staged success audits roll back atomically on rejection.
- [x] PostgreSQL: independent required denials persist once, with the correct reasons and minimized metadata.
- [x] PostgreSQL: serialization/deadlock retry boundaries and exhaustion follow the module profiles.
- [x] PostgreSQL: duplicate races, stale no-ops, lifecycle conflicts, and revoked scope follow the target policy.
- [x] PostgreSQL: successful response versions match persisted versions; expected input revisions still guard writes.
- [x] PostgreSQL: ordered locks, last-Owner protection, and access invalidation remain effective.
- [x] Run the commands below and record actual results, environment, and blockers separately.
- [x] Record dated evidence and link it from this plan and the central index.

Build once, then run suites sequentially. Restore dependencies first if the checkout requires it.

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet csharpier check .
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes
pwsh -File scripts/Test-Documentation.ps1
git diff --check
```

PostgreSQL suites require healthy Docker/Aspire. Unit tests and injected faults alone do
not prove real provider races or transaction atomicity. A setup failure is blocked evidence,
not a passing test body. Follow the [testing strategy](../../development/testing-strategy.md).

## 5. Completion and evidence status

C1–C5 are complete. See [C1 evidence](../../evidence/platform/shared-mutation-c1-evidence.md),
[C2 evidence](../../evidence/platform/shared-mutation-c2-evidence.md), and
[C3 evidence](../../evidence/platform/shared-mutation-c3-evidence.md) for commands and limits.
Property/hierarchy, Users, and Access use shared execution. The C3 full Application functional
suite passed 237 PostgreSQL test bodies, including the 85 Property/hierarchy cases.
C4 compatibility and current-guidance checks are recorded in
[C4 evidence](../../evidence/platform/shared-mutation-c4-evidence.md).
[C5 evidence](../../evidence/platform/shared-mutation-c5-evidence.md) records the final build,
334 Application unit, 57 Infrastructure unit, 70 Web, 237 Application PostgreSQL, and 13
Infrastructure PostgreSQL passes. Two explicit audit benchmarks were outside acceptance.

| Checkpoint | Status |
| --- | --- |
| C1: foundation | Complete; unit/classifier/composition checks passed |
| C2: Properties/hierarchy | Complete; unit/Web checks and 85 PostgreSQL test bodies passed |
| C3: Users/Identity/Access | Complete; unit/Web suites and 237 Application PostgreSQL test bodies passed |
| C4: migrated contracts/guidance | Complete; optional-version HTTP compatibility, source review, and current guidance aligned |
| C5: complete initiative acceptance | Complete; required suites, static checks, documentation validation and scoped final review passed; see C5 evidence |

The completion checks below apply to the whole initiative, not C1 alone.

- [x] Implementation complete: C1–C4 code, contracts, and documentation delivered.
- [x] Infrastructure-free verification complete: affected unit/Web suites and static checks pass.
- [x] PostgreSQL acceptance complete: required test bodies execute and pass with dated evidence.
- [x] Final review complete: no unresolved behavior decisions, unintended contract changes, or undocumented blockers.

Do not mark the plan complete while required PostgreSQL acceptance is blocked. Any future
scope adjustment must state deferred acceptance explicitly instead of treating implementation
completion as database or deployment proof. Frontend/live deployment acceptance is not claimed.
