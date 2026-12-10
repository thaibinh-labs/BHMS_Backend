# Invoice API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | MG-05 (`01-domain/invoice-payment-debt-specification.md`, sections 5 to 9 and 13); DEC-094 and DEC-095 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 6 plan](../../implementation/plans/stage-6-implementation-plan.md) |
| Last reviewed | 2026-12-07 (backend implemented; domain unit tests run, functional tests not run without Docker) |

Covers the base invoice of a Contract for one calendar month: generating drafts, editing, issuing
and cancelling a draft, search and detail. Payments, debt and corrections of an issued invoice
are later checkpoints. Errors follow the [Problem Details contract](../api-error-contract.md);
paging follows [pagination](../pagination.md). All routes are under
`/api/v1/properties/{propertyId}/invoices` and need the Property context.

## Concepts

- **Base invoice:** one per Contract and calendar month (`YYYY-MM`), not cancelled. It holds the
  rent and prepaid fees of its month, the arrears charges of earlier finalized periods not yet on
  an invoice, and manual lines.
- **Statuses:** `draft`, `issued`, `cancelled`. A draft is edited or cancelled; an issued invoice
  never changes. A cancelled draft frees its sources for another draft.
- **Line kinds:** `rent`, `prepaid_service`, `arrears_service`, `manual_charge`, `manual_discount`.
  Generated lines keep their inputs (days, quantity, unit amount) and are not edited. A manual
  discount is stored negative; the total of an invoice is never negative.
- **Sources:** each generated line names its source: rent of a Contract and month, a prepaid fee of a
  Contract, service and month, or a finalized charge. A source sits on at most one draft or issued
  invoice. The first invoice of a Contract includes every earlier month from its charge start that
  has no invoice line yet.
- **Eligible Contracts:** only `active` ones. After closure a Contract gets no base invoice; its
  remaining amounts go on its settlement invoice (below).
- **Prepaid amounts:** rent and prepaid fixed fees are prorated by the chargeable days of the
  month over its days. A per-person fee counts the `active` and `planned` Occupants at generation
  for every chargeable day (DEC-094).
- **Month limit:** a month may be invoiced up to the calendar month after today.
- **Code:** `INV-<Property code>-<number>`, given at issue, per Property, without gaps among issued
  invoices.
- **Prior outstanding:** what the Contract still owes on its other issued invoices at issue, after
  payments (see the [payment contract](payment-contract.md)); fixed at issue.
- **Locks:** a price version or assignment billed on an issued prepaid line cannot change, as for
  finalized charges.

## Endpoints

| Method and route | Capability | Notes |
| --- | --- | --- |
| `POST /drafts` | `invoice.manage` | Body `{ month, contractIds[1..100] }`. `Idempotency-Key` required. Returns one result per Contract |
| `POST /search` | `invoice.read` | Filters: `code`, `roomCode`, `contractId`, `recipient`, `month`, `status`, `dueFrom`, `dueTo`; `page`, `pageSize` |
| `GET /{invoiceId}` | `invoice.read` | Detail with lines, `adjustments` and `allocations`; a draft also has `warnings` |
| `PUT /{invoiceId}` | `invoice.manage` | Body `{ dueDate, note, lines[], version }`. `lines` is the full list of manual lines (`kind`, `description`, `amount` positive, `reason`) |
| `POST /{invoiceId}/issue` | `invoice.manage` | Body `{ version }` |
| `POST /{invoiceId}/cancel` | `invoice.manage` | Body `{ reason, version }`; drafts only |
| `POST /settlement` | `invoice.manage` | Body `{ contractId }`; `Idempotency-Key` required. Returns `{ invoiceId, version, cancelledDrafts, reducedAmount, reversedAllocations }`; `invoiceId` and `version` are null when nothing is owed |
| `POST /{invoiceId}/adjustments` | `invoice.correct` | Body `{ amount, description, reason, version }`; Owner only; `amount` is signed and not zero |
| `POST /{invoiceId}/cancel-issued` | `invoice.correct` | Body `{ reason, version }`; Owner only |

### Draft results

Each entry has `contractId`, `contractCode`, and either `invoiceId` and `version`, or `failure`
(`code`, `message`, `services`). Failure codes: `contract_not_found`, `contract_not_active`,
`already_invoiced`, `no_chargeable_days`, `price_missing` (`services` names them),
`nothing_to_invoice`, `no_primary_holder` (the Contract has no primary holder to address the
invoice to). One failing Contract does not stop the others. The request fails as a whole
with 400 when the month is more than one month ahead.

### Warnings

`{ code: "charges_not_finalized", month }` lists earlier months the Contract was charged in whose
charges are not final; arrears for them may still appear on a later invoice.

## Rules and errors

- Issue needs a total above zero and a due date not before today (400 `validation_failed`), and
  the prepaid prices must still be those used by the draft (409 `lifecycle_conflict`).
- An adjustment raises or lowers an issued invoice. The adjusted total (`total` in responses, issued
  total plus adjustments) may not be negative or below what is allocated to the invoice: 400
  `validation_failed`. Adjustments are listed in `adjustments` and never edited; a wrong one is
  offset by another. Debt, outstanding and settlement status use the adjusted total.
- **Allocations:** the detail lists every allocation to the invoice and every reversal of one,
  oldest first, with the payment's `paymentId` and `paymentCode`. A reversal has a negative
  `amount` and names the allocation in `reversesAllocationId`; the reversed allocation has
  `reversed` set. The amounts add up to `paid`.
- **Settlement invoice:** an `ended` Contract has at most one settlement invoice that is not
  cancelled (`isSettlement` in responses). `POST /settlement` makes its draft with everything owed
  up to the Contract's `ActualEndDate` that no invoice has yet: prepaid rent and fees prorated to the
  end date, finalized arrears charges up to the end month, and none of the sources another invoice
  holds. Manual fee lines are added by saving the draft, and the draft is issued like any other.
  When nothing is owed the other steps still apply but no settlement invoice is made, and the
  step may run again later.
  A Contract that is not `ended`, or already has a settlement invoice, is 409 `lifecycle_conflict`.
- In the same step the Contract's leftover drafts are cancelled (`cancelledDrafts`) so their
  sources are free, and each issued invoice's prepaid lines are compared with what they would be
  for the days up to the end date. The difference is taken off by a system adjustment
  (`reducedAmount`), marked as a move-out reduction, so Manager and Owner can both do it. If the
  invoice then has more allocated than its new total, the newest allocations are reversed
  (`reversedAllocations`) and the part the invoice still needs is allocated again from the same
  payment, so only the excess returns to the payments' unallocated amount. The system never
  allocates that excess to another invoice. Running it again takes off only what is still due.
- Cancelling an issued invoice needs no net allocation and no adjustment (409 `lifecycle_conflict`
  otherwise) and frees its sources for another invoice. Adjusting or cancelling an invoice that is
  not issued is 409 `lifecycle_conflict`.
- Saving, issuing or cancelling a non-draft is 409 `lifecycle_conflict`. A stale `version` is 409
  `concurrency_conflict`. A second non-cancelled invoice for the same Contract and month, or a
  source already on another invoice, is 409 `duplicate_resource`.
- The due date of a draft is the next billing day of the Contract on or after today, or today when
  the Contract has none.

## Audit

`invoice.drafts_generate` (Property, month and count), `invoice.draft_save`, `invoice.issue` (code
and total) `invoice.draft_cancel` (reason required) and the corrections `invoice.adjust` (total, reason required) and `invoice.cancel` (reason required). Descriptions and recipients stay out of
audit.
