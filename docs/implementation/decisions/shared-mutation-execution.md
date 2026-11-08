# Shared mutation execution

| Metadata | Value |
| --- | --- |
| Type | decision |
| Status | accepted |
| Owner | Backend engineering / Application mutation execution |
| Authority | [Repository instructions](../../../AGENTS.md); user-approved [implementation plan](../../archive/plans/shared-mutation-execution-plan.md); [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration); [User, permission and audit specification](../../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md) |
| Last reviewed | 2026-10-20 (C5 backend acceptance complete; limits recorded in evidence) |

## Context and authority

Property/hierarchy handlers, the Users runner, and Access repeat transaction, rollback,
tracking reset, retry, and independent denial mechanics. Error construction is already
shared. Authorization, domain rules, and audit snapshots remain module responsibilities.

The user selected staged consolidation across all three groups, retained their attempt
limits, approved neutral concurrency after technical exhaustion, distinguished explicit
stale revisions from raw concurrency, and removed conflict version enrichment. The request
to implement C1 authorizes this shared foundation; it does not migrate existing handlers.

## Decision and status

Use a scoped `MutationExecutor` composed with `MutationExecution<TState, TOutcome>`.
Each attempt returns `Result<TState>`; only success permits final save/commit. Project the
successful outcome after commit and disposal. A failed post-commit projection is an
exception, never a reported business rejection or a reason to replay a committed write.

| Responsibility | Owner |
| --- | --- |
| Begin/save/commit, rollback/dispose/reset, attempt loop | Shared executor |
| PostgreSQL/EF exception recognition | Infrastructure classifier through Application port |
| Authorization, locks, relationships, domain behavior, success audit staging | Module work callback |
| Named business-key constraint meaning | Explicit module translation callback; unknown returns null |
| Authorized actor/resource/workflow metadata and denial reason | Module attempt context and denial preparation |
| Independent denied audit after cleanup | Shared executor through existing audit service |
| Work that must commit with the business write, such as completing an Idempotency-Key | Optional scoped `IMutationCommitHook`, run after save and before commit |

Fixed profiles permit one Properties attempt or three Users/Access attempts. Retry only
known serialization/deadlock failures during work/save/commit. Raw EF or returned Identity
concurrency fails immediately. Exhaustion and raw concurrency return neutral concurrency
without denial metadata. The classifier recursively recognizes wrapped EF concurrency.

Explicit stale revisions use `MutationAttempt.RejectStaleRevision<TState>(reason)`.
Its returned error identity marks that exact business rejection; an unrelated concurrency
error is not promoted to a sensitive denial. Every shared-path concurrency error uses
`The resource changed concurrently. Reload and retry.` and omits `currentVersion`.
There is no resolver, recovery callback, or post-rollback resource enrichment query.

Known duplicate keys and explicit stale revisions require minimized denials for sensitive
mutations. Other required business reasons remain explicit. A reason-bearing rejection
requires a matching denied draft; missing/mismatched preparation is a programming error.
Malformed input, reads, technical contention, cancellation, and unknown failures do not
generate fabricated denial events. New module reason strings are delivered in C2, without
rewriting history. The plan owns the exact target reason matrix.

The executor rolls back with `CancellationToken.None`, disposes once, and resets tracking
before classification, denial, or retry. Remaining cleanup is attempted if an earlier
cleanup step fails. Cleanup, denial preparation/writing, classifier/translator faults,
and post-commit projection are outside the retryable block. Audit-contract violations and
cancellation escape directly. Caller cancellation stops a pending retry or denial; it does
not turn a successfully committed write into a rejection.

Begin-transaction faults propagate without replay because no attempt transaction was
acquired. Concurrent or nested calls on the same scoped executor are rejected before
another transaction begins. A module must not acquire an outer transaction around this
executor; the existing context/provider also rejects nested transaction acquisition.
The executor has no Access dependency and introduces no global MediatR behavior.

## Consequences and verification

C1 delivered the foundation and C2 migrated all nine Property/hierarchy commands. C3 delegates
Users/Access lifecycle mechanics to the same executor while retaining thin module coordinators.
Explicit revision guards retain known business reasons and are marked by those coordinators with
the typed stale helper; provider translators produce neutral errors without business reasons.
All mutation conflicts omit versions. Current integration guides describe the adopted paths.
See [C2 evidence](../../evidence/platform/shared-mutation-c2-evidence.md) and
[C3 evidence](../../evidence/platform/shared-mutation-c3-evidence.md). C4 aligns current contracts
and audit guidance; its [evidence](../../evidence/platform/shared-mutation-c4-evidence.md) records
compatibility checks separately from [C5 final acceptance](../../evidence/platform/shared-mutation-c5-evidence.md).
C5 reran all five required suites, including both PostgreSQL projects, and completed the scoped
review. The plan is archived as complete; frontend, deployment and large-volume benchmarks remain
outside this acceptance.

The staged migration changes Users retry exhaustion, Access raw-concurrency retry
and audit behavior, Property/hierarchy duplicate/stale audits, and mutation conflict version
disclosure. Client input revisions, successful response versions, protected Owner rules,
authorization order, and database schemas remain unchanged. Retain the generic optional
`CurrentVersion` representation and Web serializer for compatibility.

C1 unit tests exercise lifecycle and classification without database access; Web composition
checks scoped registration and resolution. They do not prove PostgreSQL rollback, commit,
races, or Identity atomicity. C2 adds focused Properties PostgreSQL evidence; C3 separately
records Users/Access provider verification and its limits. See [C1 evidence](../../evidence/platform/shared-mutation-c1-evidence.md)
and the C2 evidence linked above for executed checks.
