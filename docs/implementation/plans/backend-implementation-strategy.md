# Backend implementation strategy

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | active |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-12-03 (stage table refreshed against the code on `main`; no code or tests run) |

This is the maintained roadmap, not an implementation or deployment acceptance certificate.
The [original strategy](../../archive/history/backend-implementation-strategy.md) preserves the
template assessment and earlier proposals. Follow approved Specifications, DEC-074, and the
[application overview](../../architecture/application-overview.md) for current boundaries.

## Current implementation and remaining delivery

| Stage | Current documentation boundary | Next work |
| --- | --- | --- |
| 0–1: baseline/platform | Identity, contextual authorization, migrations, audit, safe errors/telemetry, and test boundaries exist | Maintain current contracts; do not repeat historical template cleanup |
| 2: Property/Room | Property/Building/Floor/Room workflows and local Stage 2-owned acceptance complete | Preserve downstream exclusions; proceed to the next approved module scope |
| 3: Tenant/Occupancy | Checkpoints 3.1 to 3.5 are on `main`; 3.6 to 3.8 were built inside Stage 4 | Maintain; see the [Stage 3 plan](stage-3-implementation-plan.md) |
| 4: Contract/Deposit | Slices A to G are on `main`, backend and frontend | Maintain; Debt part of AC-MG03-006 waits for Stage 6; see the [Stage 4 plan](stage-4-implementation-plan.md) |
| 5: Meter/Service | Checkpoints 5.1 to 5.3 are on `main`, backend and frontend | Maintain; see the [Stage 5 plan](stage-5-implementation-plan.md) |
| 6: Invoice/Payment/Debt | Authorized by DEC-095; not started | Follow the [Stage 6 plan](stage-6-implementation-plan.md) |
| 7: remaining MG-06 / MG-07 | Account/access/audit slices already exist; MG-07 dashboard, reports and search are built; four report budgets at 30 Properties are open ([evidence](../../evidence/stage-7/report-performance.md)) | Follow the [Stage 7 plan](stage-7-implementation-plan.md); do not treat all MG-06 requirements as delivered |
| 8: release hardening | Separate future acceptance | Establish deployment, security, recovery, integration, and release evidence |

The [completed Stage 2 plan](../../archive/plans/stage-2-implementation-plan.md) and
[traceability](../traceability/stage-2-traceability-checklist.md) record completed Stage 2-owned delivery and explicit downstream exclusions.
Completed [result refactoring](../../archive/plans/result-handling-refactor-plan.md),
[audit reads](../../archive/plans/audit-read-api-implementation-plan.md),
[authorization](../../archive/plans/property-authorization-plan.md), and
[AutoMapper adoption](../../archive/plans/automapper-implementation-plan.md) retain their recorded
scope and verification limits. AutoMapper's external real-license follow-up remains deferred.

## Implementing the next vertical slice

1. Trace the workflow to accepted requirements/decisions; resolve conflicts before changing contracts.
2. Inspect existing consumers, use cases, source, and worktree; select the smallest coherent slice.
3. Define intentional HTTP, authorization, concurrency, audit, and persistence boundaries.
4. Implement Domain invariants, Application orchestration, Infrastructure adapters, and Web contracts.
5. Add focused tests at the actual behavior boundary; review migrations when the model changes.
6. Update the module contract, plan/traceability, and dated evidence without overstating verification.

Follow the [coding standard](../../development/coding-standard.md),
[result guide](../../architecture/result-handling.md),
[testing strategy](../../development/testing-strategy.md), and
[documentation standard](../../documentation-standard.md). Do not implement future phases through
examples, generic scaffolding, or speculative endpoints. Hosting/production data conversion and
frontend delivery require their own scope and evidence.

Every Room operation uses explicit Property route context, including collection reads;
cross-Property Room discovery is removed. See the [Room contract](../../integration/properties/room-contract.md) and
[correction evidence](../../evidence/stage-2/room-property-context-correction-evidence.md).
