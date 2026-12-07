# Stage 6 implementation plan: Invoice, Payment and Debt

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | active |
| Owner | Binh Vo |
| Authority | MG-05 (`01-domain/invoice-payment-debt-specification.md` with section 13, `01-domain/invoice-payment-state-machines.md`), MG-03 `AC-MG03-006`, MG-04 section 13, MG-06 section 4.2, DEC-043–DEC-051, DEC-087, DEC-088, DEC-089, DEC-094 (rules, Accepted 2026-12-07), DEC-095 (Stage 6 authorized 2026-12-07); [backend strategy](backend-implementation-strategy.md); [Stage 5 plan](stage-5-implementation-plan.md) |
| Last reviewed | 2026-12-07 (documentation review only; no code or tests run) |

Backend only. The frontend has its own plan and starts after this one is complete. Deposit
settlement stays `[Future P2]` (DEC-094) and is not built here.

## 0. Before coding

| # | Item | Why |
| --- | --- | --- |
| 0.1 | DEC-094 and DEC-095 are committed on `feat/invoice-payment-debt` of `BHMS_Specifications` | The rules this plan follows; merge into `main` when the owner asks |
| 0.2 | Read the closest existing slice before each checkpoint: Contract/Deposit (`src/Application/Contracts`, `src/Web/Endpoints/Contracts.cs`) and Charges (`src/Application/Billing/Charges`) | New modules must look and work like the built ones |

## 1. Working rules

The [Stage 5 rules](stage-5-implementation-plan.md#1-working-rules) apply (one calculator, whole
VND as `long`, `MidpointRounding.AwayFromZero`, half-open days). In addition:

| Rule | What it means here |
| --- | --- |
| Reuse the infrastructure | `[Authorize(capability, AuthorizationScope.Property)]`, `IPropertyRequest`, `ITransactionalRequest`, `[Audited]`, `Result` and `ApplicationErrors`, `UniqueConstraints`, `IPropertySequences`, `.WithIdempotency(...)`, `.resx` messages in en and vi, pagination helpers, AutoMapper response profiles. No new layer or helper where one exists |
| Reuse the billing math | Day proration and chargeable windows come from `ChargeCalculator.Prorate` and `ChargeCalculator.ChargeableWindow`; policy lookup from `PolicyResolver`; today from `BusinessCalendar.Today` |
| Capabilities already exist | `invoice.read`, `invoice.manage`, `invoice.correct` (Owner only), `payment.record`, `payment.correct` (Owner only) are in `CapabilityCatalog` with the MG-06 grants. No catalog change |
| Store facts, derive balances | Store Invoice lines, adjustments, Payments, allocations, reversals and refunds. Adjusted total, outstanding, settlement status, overdue and Debt are computed on read, never stored |
| Never edit history | Issued lines, allocations and Payments are immutable. Corrections add rows (adjustment, reversal, void, refund, replacement) |
| Balance checks at commit | Every command that moves money locks the Invoice and Payment rows it touches (`Version` plus row lock in the transaction) and rechecks balances before saving |
| Codes | `INV-<Property code>-<number>` at issue and `PAY-<Property code>-<number>` at record, through `IPropertySequences` like `ContractSequences` |
| Commits | One commit per checkpoint on the local branch `feat/invoice-payment-debt`. No push, no PR until the owner asks |
| Tests | Write the tests each checkpoint needs; run only the test files added or changed and the tests covering changed source, with `--filter`. Build with 0 warnings and `dotnet csharpier check .` before each commit |

## 2. Checkpoints

| Order | Checkpoint | Scope | Acceptance |
| --- | --- | --- | --- |
| 1 | Invoices | Generate draft (single and batch), edit and cancel draft, issue, list, detail, prior Debt, missing-charge warning, prepaid version lock | AC-MG05-001, 002, 007 |
| 2 | Payments and Debt | Record with allocations, allocate later, unallocated amount, settlement status, overdue, Debt view, Payment list | AC-MG05-003, 004; Debt part of AC-MG03-006 |
| 3 | Owner corrections | Adjust and cancel issued Invoice, reverse allocation, void with replacement, refund | AC-MG05-005, 006 |
| 4 | Checkout settlement | Settlement Invoice, prepaid-day deduction, over-allocation reversal, leftover drafts cancelled | AC-MG05-008, 009 |

Corrections come before checkout settlement because settlement uses the adjustment and the
allocation reversal.

## 3. Checkpoint details

Module folders: `src/Domain/Invoices`, `src/Domain/Payments`, `src/Application/Invoices`,
`src/Application/Payments`; endpoints `Invoices.cs`, `Payments.cs`, `Debt.cs` under
`/api/v1/properties/{propertyId}/...`; contract docs in `docs/integration/invoices/` and
`docs/integration/payments/`.

### 3.1. Invoices

- **Domain `Invoice`:** Property, Contract, Room, kind `monthly` or `settlement`, month `YYYY-MM`
  (null for settlement), status `draft`, `issued`, `cancelled`, code (set at issue), issue date, due
  date, recipient snapshot (holder name and contact, Room code, Contract code), cancel reason, actor
  and time, `Version`. Methods guard the state machine: `Issue`, `CancelDraft`, line edits only in
  `draft`.
- **Domain `InvoiceLine`:** type `rent`, `prepaid_fee`, `arrears_charge`, `manual_charge`,
  `discount`; description; service month; quantity, unit amount, amount (`long` VND); source
  reference (`FinalizedChargeId` or `ServicePolicyVersionId`); breakdown (days, people, price).
  Discount is negative; the original total must stay above `0` at issue.
- **Prepaid calculator (pure domain):** rent and prepaid fixed fees for a Contract and month from
  the terms snapshot and the resolved policy version. Days come from `ChargeCalculator.ChargeableWindow`,
  amounts from `ChargeCalculator.Prorate`. `fixed_per_person` uses the count of `active` and `planned`
  Occupants at generation times the chargeable days (DEC-094).
- **Application:**
  - `GenerateInvoiceDraft` (Contract and month; `Idempotency-Key` required): eligible Contract
    (`active` with chargeable days in the month; none after closure, DEC-094), one non-cancelled
    `monthly` Invoice per Contract and month, prepaid lines up to the end of the month not yet
    billed, arrears lines from finalized charges not on an active line, recipient snapshot, default
    due date (next billing day on or after today, last day of the month for 29–31).
  - `GenerateInvoiceDrafts` (Property and month): runs the single path per eligible Contract and
    returns one result per Contract; a failure does not stop the others; never issues.
  - `SaveInvoiceDraft` (manual lines with reason, due date not before issue date; `Version`).
  - `CancelInvoiceDraft` (reason; frees the sources).
  - `IssueInvoice`: rechecks sources and totals, assigns the `INV-` code, sets issue date, locks the
    prepaid `ServicePolicyVersion` as used (same mark as finalized charges, DEC-088).
  - `SearchInvoices` (code, Room, Contract, Tenant, month, status, due date) and `GetInvoice` (lines
    with sources, prior Debt of the Contract shown apart, missing-charge warnings).
- **Uniqueness:** partial unique indexes for one non-cancelled `monthly` Invoice per Contract and
  month, and one active line per `FinalizedChargeId`, mapped through `UniqueConstraints`.
- **Audit:** issue and draft cancellation.
- **Tests:** AC-MG05-001 (mid-month proration, finalized sources only, prior Debt apart),
  AC-MG05-002 (duplicate source refused, issued lines immutable), AC-MG05-007 (16/11 move-in:
  1,500,000 rent and 50,000 internet; December invoice with full rent and November electricity),
  batch partial result, prepaid version lock.

### 3.2. Payments and Debt

- **Domain `Payment`:** Property, optional Contract, code, method `cash` or `bank_transfer`, amount,
  received date, reference, payer display, note, status `recorded`, `partially_refunded`,
  `refunded`, `voided`, `Version`. Bank transfer needs a reference; amount above `0`; date not in
  the future.
- **Domain `PaymentAllocation`:** Payment, Invoice, amount, status `active` or `reversed`, reversal
  reason, actor and time.
- **Balances (pure functions, one place):** adjusted total, active allocated, outstanding, Payment
  available, settlement status (`unpaid`, `partially_paid`, `paid`, `overdue`) and the `adjusted`
  badge. Queries and commands both use them.
- **Application:**
  - `RecordPayment` (`Idempotency-Key` required; initial allocations optional, recorded without any
    when the actor confirms) and `AllocatePayment`. Both lock the Payment and every target Invoice,
    recheck available and outstanding at commit, refuse another Property and non-issued Invoices,
    and return a conflict instead of shrinking an amount.
  - `SearchPayments` (method, date, reference, payer, status, has unallocated) and `GetPayment`
    (allocations, reversals, refunds, replacement link).
  - `SearchDebt` (Property, Room, Contract, Tenant, due date, overdue, outstanding range) and Debt
    totals; issued, non-cancelled, outstanding above `0` only. No write endpoint for Debt.
- **AC-MG03-006 Debt part:** a closed Contract keeps its Debt in the Debt view and the held Deposit
  never reduces it.
- **Audit:** record and allocate.
- **Tests:** AC-MG05-003 (one Payment over two Invoices, remainder unallocated), AC-MG05-004
  (overdue after due date, partial payment), cross-Property allocation refused, two concurrent
  allocations on one Invoice (second one conflicts), Debt after closure.

### 3.3. Owner corrections

- **Domain:** `InvoiceAdjustment` (Invoice, direction `increase` or `decrease`, lines, reason, actor,
  time; finalized on create) and `PaymentRefund` (Payment, amount, date, method, reference, reason).
  `Invoice.Cancel` for issued Invoices; `Payment.Void` and `Payment.Refund` guard the state machine.
- **Application (Owner only, `invoice.correct` or `payment.correct`, reason required):**
  - `AdjustInvoice`: issued and not cancelled; adjusted total not negative and not below active
    allocations.
  - `CancelIssuedInvoice`: no active allocation and no adjustment; frees its sources.
  - `ReversePaymentAllocation`: allocation becomes `reversed`, row kept.
  - `VoidPayment`: reverses every active allocation in the same transaction; refused once refunded;
    optional replacement Payment with a new code and a link to the voided one.
  - `RefundPayment`: only from unallocated net amount; total refunds not above the amount.
- **Audit:** every command above, with links between original, reversal, refund and replacement
  (MG-06 `REQ-AUDIT-005`).
- **Tests:** AC-MG05-005 (decrease allowed above allocated; cancel with an allocation refused),
  AC-MG05-006 (reverse, refund, void; history kept; balances recomputed), Manager and Cashier denied
  and audited.

### 3.4. Checkout settlement

- **Application `CreateSettlementInvoice`** (Owner or Manager, `invoice.manage`; Contract `ended`;
  one non-cancelled `settlement` Invoice per Contract; `Idempotency-Key` required). In one
  transaction:
  1. Cancel the Contract's leftover drafts and report them.
  2. For each issued Invoice with prepaid days from `ActualEndDate` on, create a system-computed
     decrease adjustment by the same proration (a whole month after `ActualEndDate` may go to zero).
     Manager may run this step; manual adjustment stays Owner only (DEC-089).
  3. When the adjusted total falls below the allocated amount, reverse the excess allocations back to
     their Payments.
  4. Create the settlement draft with prepaid days not yet billed up to `ActualEndDate`, the
     remaining finalized arrears charges, and room for manual lines. Skip it when the amount is `0`.
  The draft then follows the normal edit, issue and cancel path; its due date uses the default rule.
- **Uniqueness:** partial unique index for one non-cancelled `settlement` Invoice per Contract.
- **Audit:** settlement creation, each system adjustment and each reversal.
- **Tests:** AC-MG05-008 (21/12 end: decrease 1,064,516 rent and 35,484 internet, excess becomes
  unallocated, settlement with electricity 1/12–20/12), AC-MG05-009 (3/12 end before the December
  Invoice: settlement with 1–2/12 prepaid and remaining arrears, no adjustment), rollback when any
  step fails.

## 4. Migrations and data

- One migration per checkpoint: `AddInvoices`, `AddPayments`, `AddInvoiceCorrections`,
  `AddSettlementInvoices`. Existing data needs no backfill.
- Integer `long` VND columns; check constraints for positive amounts and known statuses, like the
  Contract and Billing tables.

## 5. Verification

- Each commit: build with 0 warnings, `dotnet csharpier check .`, and the test files added or changed
  in that checkpoint plus the tests covering the source it changed.
- `Application.FunctionalTests` and `Infrastructure.IntegrationTests` need Docker. When Docker is
  down, they are written but reported as not run.
- Done when AC-MG05-001–009 and the Debt part of AC-MG03-006 have test evidence, and the contract
  docs in `docs/integration/` match the endpoints.

## 6. Risks

- **Double allocation:** two writers on one Invoice or Payment. Guarded by row locks and the commit
  time recheck; the concurrency test needs real PostgreSQL.
- **Balance drift:** settlement status shown in a list and computed in a command could differ. One
  balance function serves both.
- **Prepaid lock:** issuing must mark the prepaid policy version as used in the same transaction, or
  the version could change after an Invoice relied on it.
- **Settlement atomicity:** cancel drafts, adjust, reverse and create the settlement Invoice must
  commit together; a partial settlement would leave Debt wrong.
