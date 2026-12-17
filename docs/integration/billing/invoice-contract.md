# Invoice API

Request and response fields are in the API reference at `/scalar`. This page holds the rules.
Errors follow the [error contract](../api-error-contract.md).

```mermaid
stateDiagram-v2
    [*] --> draft : generate
    draft --> issued : issue
    draft --> cancelled : cancel
    issued --> cancelled : cancel-issued
```

## Routes

Base: `/api/v1/properties/{propertyId}/invoices`

| Route | Needs |
| --- | --- |
| `POST /drafts` — drafts for a month, up to 100 Contracts | `invoice.manage` |
| `POST /settlement` — final invoice of an ended Contract | `invoice.manage` |
| `POST /search`, `GET /{invoiceId}` | `invoice.read` |
| `PUT /{invoiceId}`, `POST /{invoiceId}/issue`, `/cancel` | `invoice.manage` |
| `POST /{invoiceId}/adjustments`, `/cancel-issued` | `invoice.correct` (Owner) |

The two creating routes need an `Idempotency-Key`.

## Drafts

- One base invoice per active Contract and month, up to next month.
- It holds the month's rent and prepaid fees, earlier finalized utility charges not yet invoiced,
  and manual lines. The first invoice also covers earlier months that were never invoiced.
- Prepaid amounts are prorated by days.
- Each generated line has one source, and a source can be on only one invoice.
- One Contract failing does not stop the others. Each result has a draft or a failure code.
- Only manual lines can be edited. A total is never negative.

## Issue and correct

- Issuing gives the code `INV-<Property code>-<number>` and fixes the prior outstanding amount. It
  needs a total above zero and a due date not before today.
- An issued invoice never changes. An **adjustment** adds a signed amount; the adjusted total
  cannot go below zero or below what is already allocated.
- An issued invoice can be cancelled only with no allocation and no adjustment, which frees its
  sources.

## Settlement

For an ended Contract, `/settlement` drafts everything still owed up to the end date, cancels
leftover drafts and reduces prepaid amounts already billed beyond that date. Money allocated above
a reduced total returns to the payment as unallocated. A Contract has at most one settlement
invoice.

## Errors

| Case | Response |
| --- | --- |
| Wrong status, or prices changed since the draft | `409 lifecycle_conflict` |
| Stale `version` | `409 concurrency_conflict` |
| Second invoice for the month, or source already used | `409 duplicate_resource` |

Payments and debt are in the [payment page](payment-contract.md).
