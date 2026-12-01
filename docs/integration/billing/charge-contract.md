# Charge API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-04 specification](../../../../BHMS_Specifications/01-domain/meter-service-specification.md) sections 13.5, 13.7 and 13.8; [MG-05 specification](../../../../BHMS_Specifications/01-domain/invoice-payment-debt-specification.md) section 13.2; DEC-088, DEC-089, DEC-091 and DEC-092 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md) |
| Last reviewed | 2026-11-30 (slices F and G implemented; the charges list each Contract's end date and usages for the billing screens) |

Covers service usage, the arrears charges of a period and their finalization. Periods and readings are in the
[billing period contract](billing-period-contract.md); prices in the
[service contract](service-contract.md). Errors follow the
[Problem Details contract](../api-error-contract.md).

## Concepts

- **Who is charged:** every `active` or `ended` Contract whose dates touch the period. Prepaid
  series are billed with the rent by invoicing and never appear here (DEC-089).
- **Chargeable days:** `[max(period start, charge start), min(day after the period, actual end))`.
  The charge start is the Contract start, or the move-in day for `actual_move_in`.
- **One calculator** computes every charge: the preview here, and finalization later, so the
  screen and the stored result never differ.

| Method | Charge |
| --- | --- |
| `metered_room` | Units of the Room Meter during the stay × unit price |
| `fixed_per_room` | Amount × chargeable days ÷ days of the month |
| `fixed_per_person` | Amount × occupant days ÷ days of the month |
| `quantity` | Recorded usage × unit price; no usage counts as 0 |
| `included` | 0, with an explanation |
| `not_applicable` | No charge |

  Amounts round to whole VND, half away from zero.
- **Metered units:** the sum of the steps between consecutive official readings of the Room's
  Meters inside the stay. A periodic reading stands for the end of its period whatever its date;
  any other reading for the start of its day. The stay opens at the move-in reading, or at the
  last reading before the period (the Meter's initial reading when it came later, DEC-092), and
  closes at the move-out reading or the period's periodic reading. Units while the Room is empty
  are nobody's. A replacement adds the steps of both Meters.

## Capabilities

| Route | Needs |
| --- | --- |
| Record or correct usage, finalize | `billing.manage` (Owner and Manager) |
| Charges, finalized charges | `billing.read` (Owner, Manager and Cashier) |

## Routes

Base: `/api/v1/properties/{propertyId}/billing-periods/{billingPeriodId}`.

| Method and path | Purpose | Success |
| --- | --- | --- |
| `POST /usages` | Record a usage | `201` |
| `POST /usages/{serviceUsageId}/correct` | Correct a usage | `201`, the new usage |
| `GET /charges` | Charges of every Contract of the period | `200` |
| `POST /contracts/{contractId}/finalize` | Finalize an ended Contract on its own | `200`, the charges |
| `POST /finalize` | Finalize the period | `200`, the charges |
| `GET /api/v1/properties/{propertyId}/finalized-charges?contractId=&billingPeriodId=` | Finalized charges for invoicing | `200` |

### Usage

Record: `contractId`, `serviceId` (an `other` service; electricity and water are `400` on
`ServiceId`) and `quantity` (`>= 0`). One official usage per Contract, service and period; a second
one is `409 duplicate_resource`. Correct: `quantity` and `reason`; the old usage stays,
`superseded`. A finalized period is `409 lifecycle_conflict`. Response: `id`, `contractId`,
`serviceId`, `quantity`, `status`, `reason`.

### Charges

`billingPeriodId`, `code`, `status`, `blockerCount`, `total` and `contracts`, each with
`contractId`, `contractCode`, `roomId`, `roomCode`, `actualEndDate` (null while the Contract runs;
an ended Contract not yet `finalized` can be finalized on its own), `finalized`, `total`, `charges`,
`blockers` and `usages` (the official usage of each service: `id`, the one to correct,
`serviceId` and `quantity`).

Each charge: `serviceId`, `serviceCode`, `seriesId`, `versionId`, `method`, `quantity` (units,
occupant days, usage or 1), `unitPrice`, `fixedAmount`, `amount`, `chargeableDays`, `daysInMonth`,
`occupantDays`, `explanation` and `segments` (`meterId`, `fromReadingId`, `toReadingId`,
`fromValue`, `toValue`, `units`).

| Blocker | Meaning |
| --- | --- |
| `no_version` | The series the Contract uses has no active version for the month |
| `no_meter` | `metered_room` but the Room has no Meter of that utility installed by the period end (DEC-093) |
| `missing_reading` | The Contract is still there at the end and an active Meter has no periodic reading |

### Finalize

Finalizing stores each remaining Contract's charges with their breakdown, version and source
readings, never to be edited or deleted, and marks the Contract final for the period.

| Rule | Error |
| --- | --- |
| The period is not over (`today <= endDate`, DEC-092) — period only | `409 lifecycle_conflict` |
| An earlier period is still open | `409 lifecycle_conflict` |
| Any charge to store is blocked | `409 lifecycle_conflict`; nothing changes |
| A stale period `version` (body `{ "version" }`) — period only | `409 concurrency_conflict` |
| The Contract did not end in or before the period, or is already final — Contract only | `409 lifecycle_conflict` |

A Contract finalized on its own is skipped by the period finalization, so it is never charged
twice. A Room without anyone left at the period end needs no periodic reading.

After finalization:

- the period accepts no reading, correction or usage, and no move-in or closure dated in it;
- a Contract final for the period accepts no usage for it;
- a price version a finalized charge uses can no longer be changed or cancelled;
- a version or an assignment can only start after the last month with finalized charges of its
  series or Contract (DEC-088).

### Finalized charges

`contractId`, `billingPeriodId` or both. Each row: `id`, `billingPeriodId`, `month`,
`contractId`, `charge` (as in the charges above, with the stored breakdown) and `finalizedAt`.
Oldest month first.

## Audit

`billing_period.finalize` and `billing_period.contract_finalize` record the number of charges
stored (`ChargeCount`) on the period. `billing_period.usage_record` and `billing_period.usage_correct` (with the reason) record the
service code on the period. Quantities are not recorded.
