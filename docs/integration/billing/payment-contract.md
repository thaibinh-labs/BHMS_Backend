# Payment and debt API

Manual payments, their allocation to invoices, and debt. Fields are in the API reference at
`/scalar`. Errors follow the [error contract](../api-error-contract.md).

## Basics

- A Payment is money received, recorded by hand and never edited. The method is `cash` or
  `bank_transfer`; a transfer needs a reference.
- An **allocation** applies part of a payment to an issued invoice of the same Property. The rest
  stays unallocated on the payment.
- **Outstanding**, settlement status (`unpaid`, `partially_paid`, `paid`) and **overdue** are
  calculated, never stored.

## Routes

Base: `/api/v1/properties/{propertyId}`

| Route | Needs |
| --- | --- |
| `POST /payments` (`Idempotency-Key` required) | `payment.record` |
| `POST /payments/search`, `/payments/totals`, `GET /payments/{id}` | `payment.record` |
| `POST /payments/{id}/allocations` | `payment.record` |
| `POST /payments/{id}/allocations/{allocationId}/reverse` | `payment.correct` (Owner) |
| `POST /payments/{id}/void`, `/refunds` | `payment.correct` (Owner) |
| `POST /debt/search`, `/debt/totals` | `invoice.read` |

## Rules

- An allocation cannot exceed the invoice outstanding or the unallocated amount: `400`. The
  invoice must be issued: `409 lifecycle_conflict`.
- Two people allocating to the same invoice or payment get `409 concurrency_conflict`, so it is
  never overpaid.

## Corrections

Nothing is deleted; each correction is a new record with a reason.

| Action | Effect |
| --- | --- |
| Reverse an allocation | Adds a negative row; the invoice owes it again |
| Void a payment | Reverses its allocations and leaves it out of totals. A replacement can be recorded in the same step |
| Refund | Returns part of the unallocated money |

A refunded payment cannot be voided, and a voided one cannot be allocated or refunded.
