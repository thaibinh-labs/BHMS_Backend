# Stage 5 implementation plan: Meter and Service

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | draft |
| Owner | Binh Vo |
| Authority | MG-04 (`01-domain/meter-service-specification.md`, section 13), MG-03 (`01-domain/contract-deposit-specification.md`, section 15), MG-05 (`01-domain/invoice-payment-debt-specification.md`, section 13), DEC-088 and DEC-089 (Accepted 2026-11-30), DEC-090 (checkpoint 5.1 authorized 2026-11-30); [backend strategy](backend-implementation-strategy.md); [Stage 4 plan](stage-4-implementation-plan.md) |
| Last reviewed | 2026-11-30 (documentation review only; no code or tests run) |

Covers the backend, with the frontend changes each slice forces. Stage 5 produces finalized
charges for the services billed in arrears. It creates no Invoice, rent line or prepaid line; those
belong to Stage 6 (MG-05).

## 0. Before coding

| # | Item | Why |
| --- | --- | --- |
| 0.1 | Merge the DEC-088 and DEC-089 spec changes into `main` of `BHMS_Specifications` | The rules this plan follows exist only as local edits |
| 0.2 | An authorization decision for each checkpoint. Checkpoint 5.1 authorized by DEC-090 on 2026-11-30; 5.2 and 5.3 still need one | DEC-088 and DEC-089 record rules only |
| 0.3 | ~~Answer the business questions in section 5~~ Done 2026-11-30 | Q1 and Q2 shape slices B and C |
| 0.4 | Refresh the stale status in the [backend strategy](backend-implementation-strategy.md) and the [Stage 4 traceability](../traceability/stage-4-traceability.md) | Both still describe Stage 3.1 and Stage 4 as unfinished |

## 1. Working rules

The [Stage 4 rules](stage-4-implementation-plan.md#1-working-rules) apply. In addition:

| Rule | What it means here |
| --- | --- |
| One calculator | Every charge comes from one pure domain service. The preview, contract-level finalization and period finalization all call it, so screen and stored result cannot drift |
| Store only what is final | Draft charges are computed when read, not stored. Only finalized charges are persisted, with their full input snapshot and breakdown |
| Lock on first use | A reading, a policy version or an assignment is editable until a finalized charge uses it. After that it is immutable |
| Whole VND | Money is `long` VND. Rounding happens only in day proration and in allocation, `MidpointRounding.AwayFromZero` |
| Half-open days | Stays and chargeable days are `[start, end)` as in Stage 4. A periodic reading stands for the period end whatever its date in the window; a handover reading stands for the start of its day |
| Readings follow the period | A reading may not land in a finalized period. This includes a handover reading from a back-dated move-in or closure |

## 2. Checkpoints and slices

| Checkpoint | Slice | Scope | Depends on | Acceptance |
| --- | --- | --- | --- | --- |
| 5.1 | A. Meters | Meter create with `initial` reading, update, deactivate, reactivate, replace, search, detail and history | Stage 4 | AC-MG04-002 |
| 5.1 | B. Periods and readings | Open period, reading sheet, bulk periodic readings, correction by supersede | A | AC-MG04-001 |
| 5.1 | C. Handover readings | `move_in` on activation and move-in, `move_out` on closure, inside the Contract transaction | B | AC-MG04-009 |
| 5.2 | D. Services and policy versions | ServiceDefinition, policy series, versions, default series | Stage 4 | AC-MG04-003 |
| 5.2 | E. Contract assignments | Per-Contract series or `not_applicable` from a period; resolver | D | REQ-CONTRACT-006 |
| 5.3 | F. Calculator and preview | ServiceUsage, the calculator, period preview with blockers | B, C, E | AC-MG04-004/005/007/008 |
| 5.3 | G. Finalization | Contract-level finalization, period finalization, locks, finalized-charge reads for Stage 6 | F | AC-MG04-006, AC-E2E-003 (charge part) |

Each repository (backend, frontend, specifications) works on one branch, `feat/meter-service`, cut from `main` on 2026-11-30, with one commit per slice. Order: A, B, C, then D and E (D may start in parallel with A), then F, G. Slice C changes Stage 4
endpoints and must ship its frontend PR in step with the backend PR, because closure and move-in
start refusing requests without readings once a Room has a Meter.

## 3. Slice details

Module folders: `src/Domain/Billing/` and `src/Application/Billing/{Meters,Periods,Readings,Services,Charges}`,
endpoints under `/api/v1/properties/{propertyId}/...`, contract docs in `docs/integration/billing/`.
The capabilities `billing.read` and `billing.manage` already exist and are granted as MG-06 section
4.2 requires (Owner and Manager manage, Cashier reads), so no capability change is needed.

### A. Meters

- **Domain:** `Meter` (code unique in the Property, optional serial unique among active Meters, utility `electricity` or `water`, unit derived from the utility, status `active`, `inactive`, `replaced`, `ReplacedByMeterId`), `MeterCoverage` (Room ids, same Property). A Room has at most one active Room Meter and at most one active master Meter per utility (Q1). Coverage is fixed at creation, because creation records the `initial` reading.
- **Domain:** `MeterReading` (Meter, context, reading date, value as non-negative integer, status `official` or `superseded`, `SupersededById`, reason, optional `BillingPeriodId` for `periodic`, optional `ContractId` for `move_in` and `move_out`, optional replacement link).
- **Application:** `CreateMeter` (with the `initial` reading, `Idempotency-Key` required as in DEC-080), `UpdateMeter` (code, serial, note), `DeactivateMeter` (refused while an open period or a policy needs it), `ReactivateMeter` (no active-Meter conflict), `ReplaceMeter` (old `replacement_out` and new `replacement_in` on the same date, same utility, unit and coverage, old Meter `replaced`, one transaction), `SearchMeters` (code, serial, Room, utility, status), `GetMeter` (coverage, readings, replacement chain).
- **Audit:** create, deactivate, reactivate and replace are sensitive actions.
- **Tests:** Domain (coverage, one Room Meter per utility, replacement guards); functional (scope before count, replace atomic, deactivate guard); Web routes.

### B. Periods and readings

- **Domain:** `BillingPeriod` (Property, code `YYYY-MM`, start, end, status `open` or `finalized`, `Version`). The first period may start mid-month; each next period starts the day after the previous end.
- **Application:** `OpenBillingPeriod` (first one takes a start date; later ones are the next month only, once its start date has arrived), `GetReadingSheet` (every Meter whose periodic reading is required, its previous official value and a consumption preview), `RecordPeriodicReadings` (bulk: valid rows saved in one transaction, each invalid row returned with its Meter and reason), `CorrectReading` (new reading with reason; the old one `superseded`; refused when the period is finalized or a finalized charge uses it), `SearchReadings`.
- **Rules:** reading date within 5 days of the period end; the value is not below the previous official value of the same Meter; one official periodic reading per Meter and period; a periodic reading of period N may not be dated after a handover reading of period N+1 on the same Meter; until checkpoint 5.3, the sheet lists every active Meter covering a Room with a Contract in the period and flags the missing ones (DEC-090); the policy-based required set of DEC-088 (Room Meter when a Contract in the period needs it, master Meter when a Contract uses a master policy) takes effect with finalization in slice G.
- **Concurrency:** the period row is the lock point. Reading writes and finalization both check the period `Version` in their transaction.
- **Tests:** AC-MG04-001 (100 then 145 gives 45; 99 refused), bulk partial save, supersede chain, finalized-period refusal.

### C. Handover readings

- **Contract change:** `ActivateContractCommand` (when it has a move-in date), `ConfirmMoveInCommand` and `CloseContractCommand` get `Readings: [{ MeterId, Value }]`. The handler works out the required set (move-in: active Room Meters of the Room; closure of a Contract that moved in: every active Meter covering the Room, master included) and refuses a missing, extra or lower reading with a validation error naming the Meter. Readings are written in the same `MutationExecutor` transaction as the Contract, Occupancy and Room change.
- **Rules:** a handover reading dated in a finalized period is refused, so a back-dated move-in or closure into a finalized period fails; a `move_out` and a `move_in` on the same Meter and day must be equal; a Room with no Meter needs no readings, so existing behavior holds.
- **Docs:** update `docs/integration/contracts/contract-contract.md` and the Contract detail response (the Meters that will be required, so the screen can ask for them).
- **Frontend:** activation, move-in and closure dialogs ask for one value per required Meter, showing the previous value. Same PR timing as the backend.
- **Tests:** AC-MG04-009 (missing `move_out` refused, nothing changes), rollback when the reading write fails, a Room without Meters still closes.

### D. Services and policy versions

- **Domain:** `ServiceDefinition` (Property, code unique in the Property, name, category `electricity`, `water` or `other`, active flag). `ServicePolicySeries` (service, name, timing `prepaid` or `arrears`, `IsDefault`; exactly one default per service). `ServicePolicyVersion` (series, start period `YYYY-MM`, method, unit price, fixed amount, tiers, free allowance, status `draft`, `active`, `cancelled`, `FirstUsedAt`).
- **Rules:** a prepaid series only takes `fixed_per_room`, `fixed_per_person`, `included` or `not_applicable` versions; metered methods need an `electricity` or `water` service; tiers are contiguous and ascending, the last may be open-ended; `tiered_metered` is for Room Meters only; amounts are non-negative.
- **Version rule (DEC-088):** a version has a start period and no end. A period uses the active version with the latest start not after it. Draft and active versions are editable, with reason and audit, until first use; then immutable. An unused active version can be cancelled. A new version may start at any period in which the series has no finalized (or, from Stage 6, issued) amount.
- **Application:** service create and update, series create and update, `SetDefaultSeries`, version create, update, publish and cancel, `ResolvePolicy` (series and version for a Contract, service and period).
- **Audit:** publish, cancel, edit of an active version, default change.
- **Tests:** AC-MG04-003 (June and July resolve different versions; editing a used version refused), start-period guard, prepaid method guard.

### E. Contract assignments

- **Domain:** `ContractServiceAssignment` (Contract, service, series or `not_applicable`, start period, reason). Same lock rule: it may start only at a period where the Contract has no finalized or issued amount of that service.
- **Application:** `SetContractServiceAssignment` (Contract `draft`, `pending_signature` or `active`), list on the Contract detail, and the resolver: assignment if any, otherwise the default series, then the version for the period.
- **Tests:** default resolution, override from a chosen period, refusal before a finalized period, history kept.

### F. Calculator and preview

- **ServiceUsage:** `RecordServiceUsage` per Contract, service and period (non-negative integer), corrected by a new record with reason while the period is open. Missing usage counts as 0.
- **Calculator (pure domain service):** input is the period, the Contract's stays and chargeable days, resolved policies, official readings and usages; output is one charge per Contract and arrears service with a breakdown. It covers:
  - Room Meter segments between consecutive official readings inside the stay; vacant consumption left unallocated.
  - Replacement inside the period: segment sum per Meter, tiers on the sum.
  - Master Meter: one segment per pair of consecutive official readings; segment amount split by occupant-days or room-days; `planned` stays excluded; a segment with no eligible days stays unallocated and is reported; residual by Room code ascending.
  - Fixed arrears charges prorated by chargeable days or occupant-days over the days of the month.
  - Free allowance prorated by stay days, rounded down.
  - `included` as a zero charge with an explanation; `not_applicable` produces nothing.
- **Preview:** `GetPeriodCharges` computes on read and returns each charge with its breakdown, plus blockers grouped by Room and service (missing reading, no version, Room Meter missing for `metered_room`, master Meter missing for a master method).
- **Tests:** golden unit tests for every method and for AC-MG04-004, 005, 007 and 008, including the December example in MG-05 section 13.6 inputs; rounding conservation (allocated total equals segment amount) over generated cases.

### G. Finalization

- **Contract-level:** `FinalizeContractCharges` for an `ended` Contract once all its inputs in the period are official. Stores the charges, marks the used readings and versions, and is skipped later by period finalization.
- **Period:** `FinalizeBillingPeriod` requires the previous period finalized and no blocker. In one transaction it recomputes every remaining charge, stores it with its snapshot, marks used readings, versions and assignments, and sets the period `finalized`. Any failure leaves the period `open`.
- **Reads for Stage 6:** finalized charges by Contract and period, with source references and breakdown.
- **Concurrency:** finalization against a reading write and against a Contract closure on the same Property, tested against real PostgreSQL.
- **Tests:** AC-MG04-006 (immutable after finalize, no Invoice created, a missing input fails the whole finalization), order guard, contract-level then period finalization without double counting.

## 4. Migrations and data

- One migration per slice. Existing Properties get no Meters, services or periods: nothing changes for them until an Owner or Manager sets these up.
- Contracts active before a Meter exists use its `initial` reading as their baseline.

## 5. Business questions

Answered by the owner on 2026-11-30 and recorded in MG-04 sections 13.2 and 13.4.

| # | Question | Answer |
| --- | --- | --- |
| Q1 | May a Room be covered by more than one active master Meter of the same utility? | No. One master Meter per utility per Room, otherwise the charge source is ambiguous. Enforced in slice A |
| Q2 | May a move-in or closure be back-dated into a finalized period? | No. It would add a reading to a finalized period; the correction goes through Stage 6 adjustment. Enforced in slice C |
| Q3 | When may the next period be opened? | Once its start date has arrived. Enforced in slice B |

## 6. Technical items

| # | Item | Needed before |
| --- | --- | --- |
| 1 | Error codes for the new conflicts (finalized period, used version, missing handover reading) | Each slice contract doc |
| 2 | Breakdown shape stored with a finalized charge (JSON column or child rows) | Slice G |
| 3 | Whether `FirstUsedAt` lives on versions and assignments or is derived from finalized charges | Slice D |

## 7. Verification

- Each commit: tier 2 from `CLAUDE.md`, chained with `&&`.
- Each pull request: the full suite once in the background, plus the frontend checks for slice C.
- Slice G concurrency tests run against real PostgreSQL.
- Done when AC-MG04-001–009 have test evidence, all PRs are merged, and one live run covers: create Meters, open a period, move a Contract in with readings, record periodic readings and usage, close a Contract mid-month with readings, finalize it, then finalize the period.

## 8. Risks

- **Stage 4 contract change:** slice C makes activation, move-in and closure stricter. Backend and frontend PRs must merge together.
- **Calculator correctness:** segments, proration and allocation interact. The golden tests and the conservation test are the guard; the preview and the finalizers must share the calculator.
- **Lock bookkeeping:** "used" must be set in the same transaction as the finalized charge, or a version could change after a charge relied on it.
- **Stage 6 coupling:** prepaid lines also mark versions as used. Stage 6 must apply the same lock when it issues an Invoice.
