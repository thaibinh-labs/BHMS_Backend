# Contract service API

Which price series a Contract uses for each service, month by month. Fields are in the API
reference at `/scalar`.

## Routes

Base: `/api/v1/properties/{propertyId}/contracts/{contractId}/services`

| Route | Needs |
| --- | --- |
| `GET /?month=YYYY-MM` — what applies, and the history | `billing.read` |
| `POST /` — add an assignment from a month, with a reason | `billing.manage` |

## Rules

- Without an assignment a Contract uses the service's default series.
- An assignment picks another `series`, `not_applicable` (no charge) or `default`. It can change
  while the Contract is active.
- Assignments are never edited. The latest one that has started wins.
- It cannot start in or before a finalized month, and ended or cancelled Contracts take none:
  `409 lifecycle_conflict`.
