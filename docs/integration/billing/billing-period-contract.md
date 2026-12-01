# Billing period and reading API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-04 specification](../../../../BHMS_Specifications/01-domain/meter-service-specification.md) sections 13.2 and 13.4; DEC-088 and DEC-090 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 5 plan](../../implementation/plans/stage-5-implementation-plan.md) |
| Last reviewed | 2026-11-30 (slice B implemented: periods, reading sheet, periodic readings and corrections) |

Covers billing periods, the reading sheet, bulk periodic readings, corrections and the reading
list. Meters themselves are in the [Meter contract](meter-contract.md). Errors follow the
[Problem Details contract](../api-error-contract.md); paging follows [pagination](../pagination.md).
Service usage and the charges of a period are in the [charge contract](charge-contract.md).

## Concepts

- **Billing period:** one calendar month of a Property, coded `YYYY-MM`, status `open` or
  `finalized`. Only the first period may start mid-month; each next one is the next month, so
  periods never overlap and never leave a gap. Finalization is in the
  [charge contract](charge-contract.md).
- **Opening:** the first period takes a start date that has arrived. Every later period opens
  once its first day has arrived (owner decision of 2026-11-30). More than one period may be open.
- **Reading window:** a periodic reading of a period is dated from five days before to five days
  after the period end, and never in the future. Whatever its date, it stands for the period end.
- **One periodic reading per Meter and period.** A wrong one is corrected, never edited.
- **Neighbours:** a reading is not before or below the official reading just before it on the
  same Meter, and not after or above the one just after it.
- **Required Meters:** a periodic reading is required for every active Meter of a Room where a
  Contract still there at the period end uses `metered_room` for that utility (DEC-092). The
  sheet marks them `required`.
- **Meters of a period:** a Meter is part of a period only when its opening reading (`initial`,
  or `replacement_in` after a replacement) is dated no later than the period end (DEC-093). A
  later Meter is left off the sheet, never required and refused with `meter_not_in_period`.

## Capabilities

| Route | Needs |
| --- | --- |
| Open a period, record readings, correct a reading | `billing.manage` (Owner and Manager) |
| List periods, reading sheet, reading list | `billing.read` (Owner, Manager and Cashier) |

## Routes

| Method and path | Purpose | Success |
| --- | --- | --- |
| `POST /api/v1/properties/{propertyId}/billing-periods` | Open the next period | `201`, the period |
| `GET /api/v1/properties/{propertyId}/billing-periods` | List periods, newest first | `200`, page of periods |
| `GET .../billing-periods/{billingPeriodId}/reading-sheet` | Reading sheet | `200` |
| `POST .../billing-periods/{billingPeriodId}/readings` | Record periodic readings in bulk | `200`, recorded and rejected rows |
| `POST /api/v1/properties/{propertyId}/meter-readings/search` | List readings | `200`, page of readings |
| `POST .../meter-readings/{meterReadingId}/correct` | Correct a periodic reading | `201`, the new reading |

A period or reading of another Property returns the same `404 resource_not_found` as a missing one.

### Period

`id`, `propertyId`, `code`, `startDate`, `endDate`, `status`, `readingWindowStart`,
`readingWindowEnd`, `version`.

### Open

`Idempotency-Key` is required (DEC-080). Body: `startDate`, optional.

| Case | Result |
| --- | --- |
| No period yet and no `startDate` | `400` on `StartDate` |
| No period yet, `startDate` in the future | `409 lifecycle_conflict` |
| A later period with a `startDate` other than the next month's first day | `400` on `StartDate` |
| The next month's first day has not arrived | `409 lifecycle_conflict` |
| The same month opened twice in a race | `409 duplicate_resource` |

### Reading sheet

`period`, `missingCount` (required rows without a reading) and `rows`, one per active Meter,
ordered by Meter code: `meterId`, `meterCode`, `utility`, `unit`, `roomId`, `roomCode`, `required`,
`previousReadingDate`, `previousValue` (the latest other official reading up to this period's
reading, or up to the window end), `readingId`, `readingDate`, `value` (this period's reading) and
`consumption` (`value - previousValue` when both exist; replacements inside the period are
handled by charge calculation, not here).

### Record readings

Body: `readings`, 1 to 500 rows of `meterId`, `readingDate`, `value`. The period must be `open`
(`409 lifecycle_conflict` otherwise). Valid rows are saved together; each invalid row is returned
in `rejected` and never blocks the others.

| `reason` | Meaning |
| --- | --- |
| `meter_not_found` | Not a Meter of this Property |
| `meter_not_active` | The Meter is inactive or replaced |
| `meter_not_in_period` | The Meter was installed after the period end (DEC-093) |
| `repeated_in_request` | The Meter appeared earlier in the same request |
| `already_recorded` | The Meter already has an official reading for this period; correct it instead |
| `date_invalid` | Outside the reading window, in the future, or out of order with a neighbour |
| `value_invalid` | Below the previous or above the next official reading |

Response: `recorded` (`meterId`, `readingId`) and `rejected` (`meterId`, `reason`, `message`). A
request that saves nothing records no audit.

### Correct

Body: `readingDate`, `value`, `reason` (required). Only an official periodic reading of an open
period can be corrected; anything else is `409 lifecycle_conflict`. The new reading keeps the
Meter, context and period, stays in the window, and fits between the neighbours other than the
reading it replaces (`400` on `ReadingDate` or `Value`). The old reading stays, `superseded`, with
`supersededById`. The response is the new reading.

### Reading list

Body: `meterId`, `billingPeriodId`, `context`, `status`, `page`, `pageSize`. Newest reading date
first, superseded readings included. Each row: `id`, `meterId`, `meterCode`, `context`,
`readingDate`, `value`, `status`, `billingPeriodId`, `reason`, `supersededById`, `recordedAt`.

## Meter status

Stopping a Meter (see the [Meter contract](meter-contract.md)) is refused with
`409 lifecycle_conflict` while an open period requires it and it has no reading for that period.

## Audit

Reading values are never recorded.

| Action | Resource | Recorded |
| --- | --- | --- |
| `billing_period.open` | `BillingPeriod` | `Code` |
| `billing_period.readings_record` | `BillingPeriod` | `RecordedCount`, the period code |
| `meter.reading_correct` | `Meter` | the reason |

## Not in this slice

Handover readings are recorded by the Contract routes ([Contract contract](../contracts/contract-contract.md)).
