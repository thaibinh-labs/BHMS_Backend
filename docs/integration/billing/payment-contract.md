# Payment and debt API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | MG-05 (`01-domain/invoice-payment-debt-specification.md`); DEC-094 to DEC-096 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 6 plan](../../implementation/plans/stage-6-implementation-plan.md) |
| Last reviewed | 2026-12-07 (backend implemented; domain, unit and functional tests run for this contract) |

Covers recording a manual payment, allocating it to issued invoices, payment search and totals,
and the derived debt list. Corrections (void, replacement, reversal, refund) are later
checkpoints. Errors follow the [Problem Details contract](../api-error-contract.md); paging
follows [pagination](../pagination.md). Routes are under `/api/v1/properties/{propertyId}` and
need the Property context.

## Concepts

- **Payment:** money received, recorded by hand, immutable. Code `PAY-<Property code>-<number>`.
  The amount is above zero, the date is today or earlier, and a bank transfer needs a reference.
  `method` is `cash` or `bank_transfer`. `contractId` is optional and only helps find money.
- **Allocation:** part of a payment set against one issued invoice of the same Property, of any
  Contract there (DEC-094). Never edited or deleted. The unallocated part stays on
  the payment.
- **Outstanding:** invoice total less its allocations. **Settlement status:** `unpaid`,
  `partially_paid`, `paid`. **Overdue:** outstanding above zero after the due date. All three are
  derived, never stored.
- **Prior outstanding** of a later invoice counts only what is still outstanding.
- **Concurrency:** an allocation touches its invoice and payment rows, so two writers allocating
  to the same invoice or payment conflict (409 `concurrency_conflict`) instead of overpaying.

## Endpoints

There is no separate payment read capability: whoever may record payments (`payment.record`) may
also search and read them, and the corrections need `payment.correct`. Debt reads use
`invoice.read`.

| Method and route | Capability | Notes |
| --- | --- | --- |
| `POST /payments` | `payment.record` | Body `{ contractId?, amount, paymentDate, method, reference?, note?, allocations[] }`. `Idempotency-Key` required. Returns `201` with `{ id, version }` and a `Location` header |
| `POST /payments/search` | `payment.record` | Filters: `contractId`, `code`, `from`, `to`, `method`, `unallocatedOnly`, `status` (`recorded`, `partially_refunded`, `refunded`, `voided`, derived from the void and refunds); `page`, `pageSize` |
| `POST /payments/totals` | `payment.record` | Same filters; returns `{ count, total, cash, bankTransfer }` |
| `GET /payments/{paymentId}` | `payment.record` | Detail with allocations, `allocated`, `unallocated`, `version` |
| `POST /payments/{paymentId}/allocations` | `payment.record` | Body `{ allocations[1..100] { invoiceId, amount }, version }` |
| `POST /payments/{paymentId}/allocations/{allocationId}/reverse` | `payment.correct` | Body `{ reason, version }`; Owner only |
| `POST /payments/{paymentId}/void` | `payment.correct` | Body `{ reason, version, replacement? { amount, paymentDate, method, reference?, note?, allocations[] } }`; Owner only; returns the replacement's `{ id, version }` when one is given |
| `POST /payments/{paymentId}/refunds` | `payment.correct` | Body `{ amount, refundDate, method, reference?, reason, version }`; Owner only |
| `POST /debt/search` | `invoice.read` | Filters: `contractId`, `roomCode`, `recipient`, `overdueOnly`, `dueFrom`, `dueTo`, `minOutstanding`, `maxOutstanding`; oldest due date first |
| `POST /debt/totals` | `invoice.read` | Same filters; returns `{ invoiceCount, outstanding, overdue }` |

Invoice detail and search also return `paid`, `outstanding`, `settlementStatus` and `overdue`;
these are zero, zero, null and false for a draft or cancelled invoice.

## Rules and errors

- Future date, missing bank-transfer reference, allocation above the unallocated amount or above
  the invoice outstanding, a repeated invoice in one list, or an unknown Contract: 400
  `validation_failed`.
- An invoice that is not issued, not in the Property, or not of the payment's Contract: 409
  `lifecycle_conflict`.
- A stale `version` is 409 `concurrency_conflict`.

## Corrections

Payments and allocations are never edited or deleted; the Owner corrects them with new records.

- **Reverse an allocation:** adds a negative allocation row pointing at the original
  (`reversesAllocationId`), so every sum over allocations is already net. The money becomes
  unallocated and the invoice owes it again. An allocation is reversed at most once.
- **Void a payment:** reverses every active allocation and marks the payment voided with its reason.
  A voided payment cannot be allocated or refunded, shows `unallocated` 0 and is left out of
  totals. A refunded payment cannot be voided. An optional `replacement` records a new payment of the
  same Contract in the same step; the two link through `replacesPaymentId` and
  `replacedByPaymentId`.
- **Refund:** pays part of the unallocated amount back to the tenant. It lowers `unallocated` and
  the payment totals, and cannot exceed what is left. The date is not in the future and a bank
  transfer needs a reference.
- Not correctable (voided payment, refunded payment for a void, unknown or already reversed
  allocation): 409 `lifecycle_conflict` or 400 `validation_failed` as above.

## Audit

`payment.record` (code, amount, method), `payment.allocate` (amount) and the corrections
`payment.allocation_reverse`, `payment.void` and `payment.refund` (amount, reason required). References and notes stay
out of audit.
