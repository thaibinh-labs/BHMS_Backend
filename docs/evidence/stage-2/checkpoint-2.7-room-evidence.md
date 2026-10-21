# Checkpoint 2.7 Room mutation evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Properties / backend engineering |
| Authority | [Stage 2 traceability](../../implementation/traceability/stage-2-traceability-checklist.md); [Room contract](../../integration/properties/room-contract.md) |
| Last reviewed | 2026-10-20 (local implementation and executable verification) |

## Execution and implementation

Executed on 2026-10-20 against `bcfc8ef` plus uncommitted Stage 2 changes. The focused 2.7 run
passed 48 Domain tests and 18 PostgreSQL mutation tests before reads were added. Final consolidated
verification, including additional stale lifecycle cases and normalized hidden-resource errors, is
recorded in [2.9 evidence](checkpoint-2.9-release-evidence.md).

Room resource authorization resolves the persisted Property before validation and repeats in the
Serializable mutation transaction. Update replaces editable commercial/location values while keeping
Property/code identity immutable. Selected ancestors must be active. No-op updates retain the current
version and existing success-audit behavior; stale no-ops reject before mutation. Lifecycle only
permits available/inactive transitions and requires reason/version. Update/lifecycle success audits
commit atomically; denials omit submitted values and reasons. The new RoomLifecycleAudit migration
extends the existing database snapshot check without rewriting historical migrations or data.

## Traceability

| Rows | Passing production-path tests |
| --- | --- |
| S2-27-01 | `RoomTests.InvalidUpdateShouldLeaveEveryFieldAndIdentityUnchanged`; `RoomContractTests` request/schema assertions |
| S2-27-02 | `UpdateShouldRelocateThroughAllShapesPreserveIdentityAndAuditOnlyChanges` changes only the Room proposal boundary |
| S2-27-03 | `InvalidUpdateShouldReturnFieldErrorsWithoutPartialMutation` |
| S2-27-04 | Relocation through Property/Building/Floor and `UpdateShouldRejectInactiveOrMismatchedTargetBranches` |
| S2-27-05–06 | `RoomTests.LifecycleShouldPermitOnlyAvailableInactiveTransitions`; `LifecycleShouldRequireReasonsVersionsActiveAncestorsAndMinimizedDenials` |
| S2-27-07 | Stale update/no-op assertions and `StaleLifecycleVersionShouldBeRejectedBeforeStateOrNoOpChecks` for both actions |
| S2-27-08 | `ScopedAuthorizationShouldRunBeforeFieldValidationAndNotDiscloseHiddenRooms` for all three mutations |
| S2-27-09 | Changed-field/no-op audits, minimized lifecycle denials, `PostSaveFailureShouldRollbackUpdateAndLifecycleWithTheirSuccessAudits`; 2.9 commercial audit masking |
| S2-27-10 | `RoomContractTests.OpenApiShouldExposeRoomRoutesWithWebOwnedPayloads` |

`HierarchyLifecycleAuditShouldRequireReasonAndReferenceEvenForDirectSql` now includes both Room
actions on real PostgreSQL. Existing create, hierarchy, audit and version tests were retained.
Actual Contract snapshots, current Occupancy dependencies and downstream transitions remain deferred;
no placeholder tables, history flags or fake occupant counts were added.
