# Report API

Operational and financial reports. Request and response fields are in the API reference at
`/scalar`. This page holds the rules. Errors follow the [error contract](../api-error-contract.md).

## Basics

- Reports are read-only and computed on each request. Nothing is stored.
- They cover only the Properties the caller can report on. `propertyIds` narrows that set;
  Properties outside it are silently dropped. Leave it empty for all, at most 50 ids.
- All figures of one request come from one snapshot, taken at `generatedAt`. "Today" is the date in
  Asia/Ho_Chi_Minh.
- Money is whole VND.

## Routes

All are `POST` and rate limited as `report-read`.

| Route | Needs | Returns |
| --- | --- | --- |
| `/api/v1/reports/operational/summary` | `report.operational.read` | Rooms, contracts and occupants |
| `.../operational/{rooms,contracts,occupants}/search` | `report.operational.read` | The rows behind a figure |
| `/api/v1/reports/financial/summary` | `report.financial.read` | Revenue, invoiced, debt, deposits, unallocated |
| `.../financial/revenue-series` | `report.financial.read` | Revenue by month, up to 12 |
| `.../financial/debt-breakdown` | `report.financial.read` | Overdue buckets and top 5 rooms |
| `.../financial/{revenue,debt,deposits}/search` | `report.financial.read` | The rows behind a figure |

A Cashier can read financial reports but not operational ones.

## Operational figures

- **Rentable rooms** are every Room except `inactive`. Occupancy rate is occupied divided by
  rentable.
- **Ending soon** means an active Contract whose planned end is within the next 30 days.
- Property totals add up to the overall totals.
- Tenant and contract holder names are null where the caller may not see them. Identity documents,
  birth dates and addresses are never returned.

## Financial figures

| Figure | Meaning |
| --- | --- |
| Gross revenue | Payments that are not voided, by payment date |
| Net revenue | Gross minus refunds, by refund date |
| Invoiced | Total of issued invoices by issue date. It is not revenue |
| Debt | What issued invoices still owe today; overdue means past the due date |
| Deposits | Deposits held. Never part of revenue or debt |
| Unallocated | Payment money not yet applied to an invoice |

- The summary needs `from` and `to`, at most 366 days. `compare` adds the previous period of the
  same length.
- Overdue buckets are 1–7, 8–30 and over 30 days.
- A drilldown total equals its summary figure for the same filters. Send the summary's
  `generatedAt` and `outOfDate` says whether the records changed since.
- Pages are at most 100 rows, sorted by Property so a client can group them.
