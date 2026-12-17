# Charge API

Usage, utility and service charges of a billing period, and their finalization. Fields are in the
API reference at `/scalar`. Prepaid fees are billed on [invoices](invoice-contract.md), not here.

## Routes

Base: `/api/v1/properties/{propertyId}/billing-periods/{billingPeriodId}`. Writes need
`billing.manage`, reads need `billing.read`.

| Route | Purpose |
| --- | --- |
| `POST /usages`, `/usages/{id}/correct` | Record or correct a quantity |
| `GET /charges` | Preview every Contract's charges and blockers |
| `POST /contracts/{contractId}/finalize` | Finalize one ended Contract |
| `POST /finalize` | Finalize the period |
| `GET /api/v1/properties/{propertyId}/finalized-charges` | Stored charges |

## How a charge is calculated

The preview and the stored result use the same calculator. Amounts round to whole VND.

| Method | Charge |
| --- | --- |
| `metered_room` | Meter units used during the stay × unit price |
| `fixed_per_room` | Amount prorated by days |
| `fixed_per_person` | Amount prorated by occupant days |
| `quantity` | Recorded usage × unit price |
| `included`, `not_applicable` | Nothing |

## Blockers

| Blocker | Meaning |
| --- | --- |
| `no_version` | No price for the month |
| `no_meter` | Charged by meter but the Room has none |
| `missing_reading` | A required reading is missing |

## Finalization

- The period must be over and earlier periods finalized. Any blocker stops the whole run with
  `409 lifecycle_conflict`.
- Stored charges are never edited or deleted.
- Afterwards the period takes no readings or usage, and price versions and assignments already used
  are locked.
