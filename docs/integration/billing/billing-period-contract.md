# Billing period and reading API

Request and response fields are in the API reference at `/scalar`. This page holds the rules.
Errors follow the [error contract](../api-error-contract.md).

## Routes

Base: `/api/v1/properties/{propertyId}`. Writes need `billing.manage`, reads need `billing.read`.

| Route | Purpose |
| --- | --- |
| `POST /billing-periods` (`Idempotency-Key` required) | Open the next period |
| `GET /billing-periods` | List periods |
| `GET /billing-periods/{id}/reading-sheet` | Meters and their readings for a period |
| `POST /billing-periods/{id}/readings` | Record up to 500 readings |
| `POST /meter-readings/search` | List readings |
| `POST /meter-readings/{id}/correct` | Correct a periodic reading |

## Periods

- A period is one calendar month, `open` or `finalized`. There are no gaps or overlaps; only the
  first one may start mid-month.
- A period opens once its first day has arrived. Several can be open.

## Readings

- One periodic reading per Meter and period, dated within five days of the period end.
- A reading must fit between the readings before and after it.
- A reading is **required** when a Contract in the Room is charged by meter. Meters installed after
  the period end are left out.
- In a bulk save, valid rows are saved and invalid ones are returned in `rejected` with a reason.
- A wrong reading is corrected with a reason, only while the period is open. The old one stays as
  `superseded`.

Charges and finalization are in the [charge page](charge-contract.md).
