# Stage 4 traceability: Contract and Deposit (backend)

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); MG-03, MG-02 and DEC-086 in BHMS_Specifications; [Contract contract](../../integration/contracts/contract-contract.md); [Stage 4 plan](../plans/stage-4-implementation-plan.md) |
| Last reviewed | 2026-11-22 (backend implemented on local branches; no PR opened, frontend not started) |

Scope follows the [Stage 4 plan](../plans/stage-4-implementation-plan.md), slices A to G. The
ServicePolicyReference (REQ-CONTRACT-006) and the Debt part of AC-MG03-006 are not built; they
belong to Stages 5 and 6 (DEC-086).

## Branches

Each slice stacks on the one before it. The tip is `feat/tenant-room-contract-links`.

| Slice | Branch |
| --- | --- |
| A. Draft | `feat/contract-draft` |
| B. Participants | `feat/contract-participants` |
| C. Deposit | `feat/contract-deposit` |
| D. Files | `feat/contract-files` |
| E. Activation and move-in | `feat/contract-activation-move-in` |
| F. Cancel and closure | `feat/contract-cancel-closure` |
| G. Tenant and Room follow-ups | `feat/tenant-room-contract-links` |

## Acceptance

All test names are in `tests/Application.FunctionalTests/Contracts` unless noted.

| Requirement | Implementation | Test evidence |
| --- | --- | --- |
| AC-MG03-001 draft, snapshot, generated code | `Contract`, `ContractTerms`, `NextContractSequenceAsync`, `CreateContractCommandHandler` | `ContractDraftTests.CreateShouldGenerateSequentialCodesAndCopyTheRoomPrice`, `SnapshotShouldStayWhenTheRoomPriceChanges`, `ConcurrentCreatesShouldNeverShareACodeOrLeaveAGap`; Domain `ContractTests` |
| AC-MG03-002 and AC-E2E-002 one active Contract per Room | Unique index `UX_Contracts_RoomId_Active`; Room version check in `ActivateContractCommandHandler` | `ContractActivationTests.TwoContractsActivatedTogetherShouldLeaveExactlyOneWinner` (real PostgreSQL, repeated runs) |
| AC-MG03-003 deposit, then activation guard | `RecordDepositCommandHandler`, `ContractActivationCheck` | `ContractDepositTests.RecordShouldRequireTheExactAmountAReferenceForBankTransferAndAPastDate`, `ContractActivationTests.TheDetailShouldNameEveryBlockerAndActivationShouldRefuseWhileAnyRemains` |
| AC-MG03-004 activation before and after move-in | `ActivateContractCommandHandler`, `ConfirmMoveInCommandHandler` | `ActivationWithoutMoveInShouldHoldTheDepositAndWaitForTheRoom`, `ActivationWithMoveInShouldOccupyTheRoomAndStartEveryStay`, `MoveInCanBeConfirmedLaterForEveryoneAtOnce` |
| AC-MG03-005 cancel and term immutability | `CancelContractCommandHandler`; locks in update and participants | `ContractClosureTests.CancelShouldKeepADraftWithItsReasonCancelItsStaysAndLeaveTheRoomAlone`, `AnActiveContractShouldNotBeCancelledOrEditedOnlyClosed`, `ADepositShouldBlockCancelUntilItIsVoidedAndThenTheTenantLinkCanEnd` |
| AC-MG03-006 closure preserves money (deposit and stays part) | `CloseContractCommandHandler` | `ContractClosureTests.ClosureShouldEndTheStaysFreeTheRoomAndKeepTheDepositHeld`. The Debt part is Stage 6 |
| AC-MG03-007 void a wrong deposit before activation | `VoidDepositCommandHandler` | `ContractDepositTests.VoidShouldKeepTheRecordFreeTheTermsAndAllowTheCorrectDeposit`, `ContractActivationTests.ActiveTermsDepositAndParticipantsShouldStayLocked` |
| AC-MG03-008 close a Contract nobody moved into | `Contract.Close`, `Room.ReleaseAfterContract` | `ContractClosureTests.ClosingAContractNobodyMovedIntoShouldCancelTheStaysAndCreateNone`; Domain `ContractClosureTests` |
| AC-MG02-003 to 005 members, Occupants, capacity | `Contract.ReplaceParticipants`, `SaveContractParticipantsCommandHandler`, `ContractParticipantRules` | `ContractParticipantTests.SaveShouldKeepMembersAndOccupantsApartAndShowThemToAManager`, `SaveShouldRejectMoreOccupantsThanTheRoomHolds`, `SaveShouldRejectTenantsThatAreNotEligible` |
| AC-MG02-006 history survives closure | `Occupancy.EndStay`, Tenant reads | `ContractTenantAndRoomLinkTests.TheStaysOfAClosedContractShouldStayInTheHistory` |
| AC-MG02-015 hand-over day does not overlap | `Occupancy.Overlaps` (half open) | Domain `OccupancyTests`; `ContractClosureTests.ATenantMayEnterAnotherContractOnTheDayItLeavesButNotBefore`; future move-in and end dates in `ContractActivationTests.ActivationShouldValidateTheSignedAndMoveInDates` and `ContractClosureTests.ClosureShouldValidateTheEndDateAndAllowTheMoveInDayItself` |
| AC-MG02-016 link guard, then cancelled frees it | `EndTenantLinkCommandHandler` guard | `ContractParticipantTests.ATenantInAnUnfinishedContractShouldKeepItsLinkUntilRemoved`, `ContractClosureTests.ADepositShouldBlockCancelUntilItIsVoidedAndThenTheTenantLinkCanEnd` |
| BR-CONTRACT-022 atomic activation and closure | One `MutationExecutor` transaction | `ContractActivationTests.AFailureAfterTheWritesShouldLeaveEveryEntityUntouched`, `ContractClosureTests.AFailureAfterTheClosureWritesShouldLeaveEverythingUntouched` |
| REQ-CONTRACT-015 search, scope before count | `SearchContractsQueryHandler` | `ContractDraftTests.SearchShouldFilterScopeFirstAndKeepHolderNamesFromACashier` |
| DEC-086 files: 5 of 10 MB, private, read-only when finished | `ContractAttachment`, `Add/Remove/GetContractAttachment` | `ContractAttachmentTests` (limits, type, status, Cashier) |
| DEC-086 Cashier sees terms, deposit and the holder phone only | `contract.manage` gates `members` and `occupants` | `ContractDraftTests.ReadShouldStayInsideTheRoutePropertyAndHideParticipantsFromACashier`, `ContractParticipantTests.ACashierShouldNeitherSaveNorSeeParticipants` |
| BR-TENANT-009 deactivate guard; DEC-086 contact guard | `TenantContractGuards`, `DeactivateTenantCommandHandler` | `ContractTenantAndRoomLinkTests.AnActiveRoleOrAStayShouldKeepATenantActiveUntilTheContractEnds`, `ThePrimaryHolderOfAnOpenContractShouldKeepAPhoneOrAnEmail` |
| BR-OCC-014 Room occupant count | `RoomReadQuery` | `ContractTenantAndRoomLinkTests.TheRoomShouldCountOnlyActiveStaysAndShowItsContractHistory`; `RoomReadTests` |

## Migrations

`AddContracts`, `AddOccupancies`, `AddContractDeposits`, `AddContractAttachments`,
`AddContractActivation`, `AddContractClosure`. `AddOccupancies` drops the primary-holder unique
index created by `AddContracts`: moving the role in one save would trip it, so the Contract
version guards that rule instead.

## Decisions made while building

- The Cashier's restricted view keys off `contract.manage`, not `tenant.read`, because the Cashier
  holds `tenant.read`.
- Planned stays have an open end, so a Tenant planned in one unfinished Contract is blocked from
  another until the first is cancelled or the Tenant is removed.
- Files do not change the Contract `version`.
- `activationBlockers` on the detail uses the same check activation runs, so the screen and the rule
  cannot drift.
- A deposit that stands blocks cancel; there is no refund workflow in P1.

## Evidence — 2026-11-22

See the status line. The full suite result is recorded in the pull request body once one exists.
