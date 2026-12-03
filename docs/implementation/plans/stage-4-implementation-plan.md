# Stage 4 implementation plan: Contract and Deposit

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | MG-03 (`01-domain/contract-deposit-specification.md`, section 14), MG-02 (`01-domain/tenant-occupancy-specification.md`, section 14), DEC-086 (Accepted 2026-11-22), DEC-075–082; [backend strategy](backend-implementation-strategy.md) |
| Last reviewed | 2026-12-03 (status refreshed against the code on `main`; no code or tests run) |

Covers backend and frontend. DEC-086 authorizes this scope once the spec branch is merged. The plan also
takes in the Stage 3 checkpoints that waited for a real Contract (3.4, 3.6, 3.7, 3.8) and the
Tenant and Room parts that read Contract state.

## 0. Before coding

| # | Item | Why |
| --- | --- | --- |
| 0.1 | Merge the spec branch `docs/authorize-stage-4-contract-deposit` | DEC-086 is Accepted in the text, but `main` of the specs doesn't carry it until the merge |
| 0.2 | Seven extra rules at the end of DEC-086 are confirmed | Done 2026-11-22; each one shapes a slice below |
| 0.3 | Bring both checkouts to `main` | Start every branch from current `main` |

## 1. Working rules

Same rules as the [Tenant plan](tenant-update-linking-attachments-plan.md), plus these:

| Rule | What it means here |
| --- | --- |
| Follow Rooms and Tenants | One folder per operation holding `Command`, `CommandHandler` and `CommandValidator`, one type per file, full-replace `PUT` with `Version` |
| Room status moves only by orchestration | No endpoint sets `pending_move_in` or `occupied`. The Contract handlers call Room domain methods inside their own transaction |
| One transaction per lifecycle step | Activation, move-in, cancel and closure change Contract, Deposit, Occupancy and Room together, or none |
| Business dates | Use `BusinessCalendar` (Asia/Ho_Chi_Minh). Never `DateTime.UtcNow.Date` |
| No fake data | Debt does not exist before Stage 6, so closure shows held Deposit only and says Debt is not available yet |
| One migration per slice | Never edit a shared migration |
| Spec first | If code and spec disagree, stop and fix the spec in `BHMS_Specifications` |

Every backend slice uses the same commit shape as the Tenant plan: contract doc, Domain, audit
definition and migration, one commit per command or query, endpoints, as-built doc. Each commit
passes tier 2. Branches are named by content, backend first, frontend after the backend merges.

## 2. Slice map

| Slice | Branch | Scope | Depends on | Acceptance |
| --- | --- | --- | --- | --- |
| A. Draft | `feat/contract-draft` | Create, update, submit, revise, list, search, detail; terms snapshot; generated code | Stage 3 | AC-MG03-001 |
| B. Participants | `feat/contract-participants` | ContractMembers, planned Occupants, capacity, overlap, Tenant link guard | A | AC-MG02-003/004/005, AC-MG02-016 |
| C. Deposit | `feat/contract-deposit` | Record, void, term lock, Deposit list, Cashier view | A | AC-MG03-003 (record part), AC-MG03-007 |
| D. Files | `feat/contract-files` | Contract files, 5 files of 10 MB | A | none in the spec; covered by section 14.5 tests |
| E. Activation and move-in | `feat/contract-activation-move-in` | Sign and activate, confirm move-in, Occupancy `planned → active`, Room transitions, concurrency | B, C | AC-MG03-002/003/004, AC-MG02-015, AC-E2E-002 |
| F. Cancel and closure | `feat/contract-cancel-closure` | Cancel, administrative closure, closure of a never-moved-in Contract | E | AC-MG03-005/006/008, AC-MG02-006 |
| G. Tenant and Room follow-ups | `feat/tenant-room-contract-links` | Deactivate and reactivate Tenant, primary-contact guard, Contract roles and Occupancy history on Tenant, Contract history and occupant count on Room | F | REQ-TENANT-004/007, AC-MG02-006 |

Order: A, then B, C and D in any order, then E, F, G. Each slice ships as a backend PR and then a
frontend PR.

## 3. Slice details

### A. Draft

- **Domain:** `Contract` with owned `ContractTermsSnapshot` (rent, VND, billing day, charge-start basis, agreed deposit, text terms, note). `ContractMember` exists here only for the PrimaryContractHolder, which a draft must have. Status `draft` and `pending_signature`, transitions guarded by the state machine.
- **Code:** generated per Property inside the creating transaction, from a per-Property counter row locked for update, as `HD-<PropertyCode>-<NNNN>` (for example `HD-TRO01-0007`). Never reset, never reused.
- **Application:** `CreateContract` (Room, start date, rent copied from the Room price and editable, primary holder, `Idempotency-Key` required), `UpdateContract` (draft only, full replace, `Version`), `SubmitContract` (checks billing day, charge basis and agreed deposit), `ReviseContract` (`pending_signature → draft`), `SearchContracts`, `GetContract`.
- **Rules to check in handlers:** Room belongs to the actor's Property scope and isn't `inactive`; the primary holder has an active link at that Property (DEC-086) and a phone or email (BR-OCC-004); planned end date isn't before the start date; money is non-negative VND.
- **Read access:** `contract.read` at the Property. Property scope is applied before filter, count and paging.
- **Cashier:** a read projection with terms only; participant data omitted (reuse the sensitive-field mechanism).
- **Tests:** Domain (transitions, date and money rules); Application.FunctionalTests (snapshot stays when the Room price changes, scope before count, replay); Infrastructure.IntegrationTests (migration, unique code); Web.FunctionalTests.
- **Frontend:** `features/contracts`, route `contract-deposit` switched to `available`, list with filters (code, Room, holder, status, dates), draft form, detail with Summary and Terms, read-only locks with the reason.

### B. Participants

- **Domain:** `ContractMember` list (one primary, no duplicates), planned `Occupancy` (`planned`, planned start date) with `[start, end)` overlap check per Tenant across non-cancelled Occupancies.
- **Application:** `SaveContractParticipants` as a full replace of the plan while the Contract is `draft`. Checks: Tenant `active`, active link at the Contract's Property, planned Occupants don't exceed Room capacity, no overlap, exactly one primary.
- **Tenant guard:** `EndTenantLink` refuses while the Tenant is a participant of a draft, pending or active Contract at that Property. This edits a Stage 3 handler, so it is its own commit with a test.
- **Frontend:** participant editor with the primary indicator, separate "holder" and "occupant" lists, capacity counter, error for ending a link in use.

### C. Deposit

- **Domain:** `ContractDeposit` as its own entity, status `collected`, `held`, `voided`. Collected amount equals the agreed amount; no Deposit when the agreed amount is 0; bank transfer needs a reference; collection date not in the future. Only one non-voided Deposit per Contract.
- **Application:** `RecordDeposit` (`deposit.record`, `Idempotency-Key` required), `VoidDeposit` (reason required, draft or pending only), `ListDeposits` (Property, Room, Contract, status, date, method).
- **Locks:** with a `collected` Deposit, `UpdateContract` refuses rent, agreed deposit, Room and participant changes, naming the field. Void lifts the lock.
- **Audit:** record and void are sensitive actions with actor, time and reason.
- **Frontend:** Deposit panel on the Contract, record form (Cashier included), void dialog with reason, locked fields with an explanation.

### D. Files

- Reuse `IFileStore` and the content check from Tenant attachments. New `ContractAttachment` entity and migration. Limits: 5 files, 10 MB, image or PDF; `contract.manage` to write, `contract.read` to read; read-only when `ended` or `cancelled`. Audit records the event, never the content.
- **Frontend:** file panel with the new limits; same preview rules as Tenant files.

### E. Activation and move-in

- **Application:** `ActivateContract` needs `pending_signature`, a recorded signed confirmation, at least one planned Occupant, and a `collected` Deposit when the agreed amount is above 0. It revalidates Room (`available`, or `pending_move_in` from this Contract), participants, capacity and overlap, then in one transaction locks the snapshot, sets Contract `active`, Deposit `held`, and moves Room and Occupancies depending on whether move-in is confirmed. `ConfirmMoveIn` handles the second step for a `pending_move_in` Contract.
- **Exclusivity:** a unique partial index allows one `active` Contract per Room, and the Room status change checks the status it expects. The second of two racing activations fails with a lifecycle conflict.
- **Signed confirmation:** record the signed date entered by the actor (not in the future, not before the Contract start date), plus who confirmed and the server time.
- **Tests:** a real concurrent activation test against PostgreSQL (two transactions), all-or-nothing rollback when a step fails, both move-in paths.
- **Frontend:** activation checklist showing what is missing, a "Sign and activate" action, a move-in confirmation, a conflict state.

### F. Cancel and closure

- **Application:** `CancelContract` (draft or pending, no `collected` Deposit, reason, Room unchanged, Occupancies `cancelled`). `CloseContract` (active only; actual end date valid per DEC-086; Occupancy `active` becomes `ended`, `planned` becomes `cancelled`; Room goes to `available`, or `inactive` only from `occupied`; Deposit stays `held`).
- **Frontend:** cancel dialog with the Deposit hint ("void it first"), closure dialog showing held Deposit and a note that Debt isn't available yet, no refund or deduction action.

### G. Tenant and Room follow-ups

- **Tenant:** `DeactivateTenant` and `ReactivateTenant` (reason required, repeat has no second effect or audit, guard per BR-TENANT-009). Primary-contact guard in `UpdateTenant`. Tenant detail gets Contract roles and Occupancy history as separate sections, so one failing section doesn't hide the profile.
- **Room:** `CurrentOccupantCount` is computed from `active` Occupancies with the same query rule the capacity check uses. The backend returns a number every time. The frontend schema already accepts a number or null, so the wire change is not breaking; update the Room contract doc and the tests that expect null, and drop the "no data yet" fallback in the same frontend PR. Room detail shows Contract history.
- **Room deactivation:** re-check the existing guard now that Contract state exists.
- **Frontend:** deactivate and reactivate actions, the two Tenant sections, Room occupant count and history.

## 4. Settled on 2026-11-22 and remaining technical items

Settled: signed confirmation, code format, the Stage 5 policy direction, the AC-MG03-006 split and the occupant count (all recorded in DEC-086 or the slices above). Only technical items remain.

| # | Item | Needed before |
| --- | --- | --- |
| 1 | Counter table design for the Contract code (lock and storage) | Slice A contract doc |
| 2 | Exact error codes for the new lifecycle conflicts | Each slice contract doc |

## 5. Verification

- Each commit: tier 2 from `CLAUDE.md`, chained with `&&`.
- Each pull request: the full suite once in the background, plus the frontend checks (`check-types`, `lint`, related tests, `check-boundaries`).
- Slice E needs the concurrency test to run against real PostgreSQL, not a mock.
- Evidence: one live run against the real backend per slice, recorded in the PR body. Mock-based frontend tests don't count as integration evidence.
- Done when AC-MG03-001–008, AC-MG02-003–006/015/016 and AC-E2E-002 have test evidence (AC-MG03-006 is split: the Debt part is accepted in Stage 6), all PRs are merged, and a live run covers create Contract, record Deposit, activate, move in and close.

## 6. Risks

- **Concurrency on the Room:** two layers guard it, the partial unique index and the expected-status check. If either is missing, a lost race could leave a Room `occupied` with two Contracts.
- **Edits to Stage 3 code:** the link guard (slice B) and the Tenant guards (slice G) change shipped handlers; each gets its own commit and test.
- **Service policy and Stage 5:** DEC-086 sets the direction (default resolved per BillingPeriod, overrides as a separate MG-04 record), so the snapshot stays untouched. Stage 5 must still confirm it in its own plan.
- **Size:** seven slices and fourteen PRs. Cancel and closure must not slip behind the Deposit work, because a Contract that can't be closed blocks the first end-to-end run.

## Status and evidence

- 2026-12-03: slices A to G are on `main` in the backend (`src/Application/Contracts/Commands`:
  create, update, submit, revise, participants, deposit record and void, files, activate, confirm
  move-in, cancel, close; Tenant status change with the Contract guards) and in the frontend
  (Contract and Deposit screens, Contract and stay history on the Tenant and the Room).
  The Contract service assignment is built in Stage 5 (`SetContractServiceAssignment`); the Debt part
  of AC-MG03-006 waits for Stage 6.
