# Report API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | MG-07 (`02-reports/dashboard-reports-nfr-specification.md`); DEC-096 and DEC-097 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 7 plan](../../implementation/plans/stage-7-implementation-plan.md) |
| Last reviewed | 2026-12-10 (operational and financial reports implemented; unit, PostgreSQL and web tests run for this contract) |

Covers the operational reports (a summary and three drilldown lists) and the financial reports
(a summary, a monthly series, a Debt breakdown and drilldown lists). Errors follow the [Problem Details contract](../api-error-contract.md);
paging follows [pagination](../pagination.md). Every report is read-only, derives its figures on
each request and sends `Cache-Control: no-store`.

## Concepts

- **Scope:** a report reads the Properties the caller can reach with `report.operational.read`.
  `propertyIds` narrows that set and never widens it: a Property outside the caller's reach is
  dropped without an error, and a selection with nothing left returns zeros and empty lists, not an
  error. An empty or missing `propertyIds` means every Property in reach. At most 50 ids.
- **Applied Properties:** every response returns `propertyIds`, the Properties actually read. For
  a caller with global access and no selection, the two summaries list every Property, while a
  drilldown page, `/revenue-series` and `/debt-breakdown` return it empty, which means every
  Property.
- **Snapshot:** all queries of one request run in one read-only snapshot, and `generatedAt` is the
  time that snapshot was taken. A summary figure and a drilldown total for the same filters agree
  when their data has not changed in between.
- **Business date:** "today" is the Asia/Ho_Chi_Minh date at `generatedAt`, for every report, so a summary, a drilldown and a search that read one snapshot agree across midnight.

## Endpoints

All routes are `POST` under `/api/v1/reports/operational`, need `report.operational.read`, and
belong to the `report-read` rate limit. A caller without the capability (a Cashier) gets `403` and
no aggregate.

| Route | Body (all optional) | Returns |
| --- | --- | --- |
| `/summary` | `propertyIds` | `{ generatedAt, propertyIds, totals, properties[] }` |
| `/rooms/search` | `propertyIds`, `buildingId`, `floorId`, `typeLabel`, `status`, `page`, `pageSize` | A report page of Rooms |
| `/contracts/search` | `propertyIds`, `roomId`, `startFrom`, `startTo`, `endingSoon`, `page`, `pageSize` | A report page of active Contracts |
| `/occupants/search` | `propertyIds`, `roomId`, `page`, `pageSize` | A report page of current Occupants |

### Summary figures

`totals` and each entry of `properties[]` (`{ propertyId, code, name, figures }`) hold:

| Field | Meaning |
| --- | --- |
| `totalRooms` | Every Room in scope |
| `rentableRooms` | Rooms that are `available`, `pending_move_in` or `occupied`; `inactive` Rooms are excluded |
| `availableRooms`, `occupiedRooms`, `pendingMoveInRooms`, `inactiveRooms` | Rooms by status |
| `occupancyRate` | `occupiedRooms / rentableRooms * 100`, rounded to 2 decimals; `0` when there is no rentable Room |
| `activeContracts` | Contracts with status `active` |
| `contractsEndingSoon` | Active Contracts whose planned end date is from today to 30 days ahead, both ends inclusive; a Contract with no planned end date is not counted |
| `currentOccupants` | Occupancies with status `active` |

The per-Property entries sum to `totals`, and `totals.occupancyRate` comes from the summed counts,
not from an average of rates. `properties[]` is ordered by Property code and lists every Property
read, including one with no Rooms.

### Drilldown pages

A report page is `{ generatedAt, propertyIds, items, totalCount, page, pageSize }`. `page`
defaults to 1 and `pageSize` to 20, at most 100. Sorting is fixed and ends on the row id, so pages
do not overlap.

| List | Filters | Order | Total equals |
| --- | --- | --- | --- |
| Rooms | `buildingId`, `floorId`, `typeLabel` (exact), `status` (canonical value) | Property code, Room code | `totalRooms`, or the status count when filtered by `status` |
| Contracts | `roomId`, `startFrom`, `startTo`, `endingSoon` | Property code, planned end date (none last), Contract code | `activeContracts`, or `contractsEndingSoon` with `endingSoon=true` |
| Occupants | `roomId` | Property code, Room code, Tenant name | `currentOccupants` |

Room rows: `id`, `propertyId`, `propertyCode`, `propertyName`, `code`, `buildingCode`,
`buildingName`, `floorCode`, `floorName`, `typeLabel`, `capacity`, `status`,
`currentOccupantCount`.

Contract rows: `id`, `propertyId`, `propertyCode`, `propertyName`, `code`, `roomId`, `roomCode`, `holderName`,
`startDate`, `plannedEndDate`, `status`. `holderName` is `null` for a Property where the caller
cannot manage Contracts.

Occupant rows: `id`, `propertyId`, `propertyCode`, `propertyName`, `tenantId`, `tenantName`, `tenantPhone`,
`roomId`, `roomCode`, `contractId`, `contractCode`, `startDate` (the actual move-in date).
`tenantName` and `tenantPhone` are `null` for a Property where the caller cannot read Tenants.
Identity documents, dates of birth and addresses are never returned.

## Errors

- `400 validation_failed` with field errors: a non-positive `page` or a `pageSize` above 100; more
  than 50 or an empty `propertyIds` entry; an empty `buildingId`, `floorId` or `roomId`; an
  unknown `status`; `startTo` before `startFrom`.
- `401` without a session; `403` without `report.operational.read`.
- `429` when the `report-read` limit is exceeded.

## Limits

A summary sends at most 4 SQL queries, plus the statement that opens its read-only snapshot. A drilldown page sends its rows and its count, plus one
read of the Property ids when the caller has global access and selected none.

## Financial reports

All routes are `POST` under `/api/v1/reports/financial`, need `report.financial.read` (Owner,
Manager and Cashier), belong to the `report-read` rate limit and follow the same scope, applied
Property and snapshot rules as above. A caller who holds the capability at no Property gets `403`.
Money is whole VND (`long`). Nothing is stored: every figure is computed from Payments, refunds,
Invoices, allocations and Deposits on each request.

| Route | Body | Returns |
| --- | --- | --- |
| `/summary` | `propertyIds`, `from` and `to` (required, inclusive), `compare` (default false) | `{ generatedAt, propertyIds, period, previousPeriod, totals, comparison, properties[], methods[] }` |
| `/revenue-series` | `propertyIds`, `months` (1 to 12, default 6), `to` (default today) | `{ generatedAt, propertyIds, months[] }` |
| `/debt-breakdown` | `propertyIds` | `{ generatedAt, propertyIds, debt, overdue, topRooms[] }` |

`propertyIds` of `/revenue-series` and `/debt-breakdown` is empty when the caller has global access
and selected none; it then means every Property.

### Summary

`totals` and each `properties[].figures` hold:

| Field | Meaning |
| --- | --- |
| `revenue.gross` | Payments that are not voided, by Payment date in the period, whether or not they are allocated |
| `revenue.refunded` | Refunds by refund date in the period, joined through their Payment for the Property |
| `revenue.net` | `gross - refunded` |
| `invoiced` | Adjusted total (original plus adjustments) of Invoices that are `issued`, by issue date in the period. It is not revenue, and no collected-over-invoiced percentage is offered |
| `debt` | `invoiceCount`, `outstanding`, `overdue` (due date strictly before today) and `notYetDue` (`outstanding - overdue`) of issued Invoices at `generatedAt`, ended Contracts included |
| `deposits` | `heldCount` and `heldTotal` of Deposits with status `held`, ended Contracts included. Deposits are never part of revenue or Debt |
| `unallocated` | `paymentCount` and `amount` of Payments that are not voided with `amount - active allocations - refunds` above 0; a current snapshot, not limited to the period |

`totals` are the sums of `properties[]`, and `methods[]` (`cash`, `bank_transfer`, each with `gross`,
`refunded` and `net`) sums to `totals.revenue`. A refund counts under its own method.

With `compare`, `previousPeriod` is the range of the same length that ends the day before `from`, and
`comparison` has `gross`, `refunded`, `net` and `invoiced`, each `{ previous, delta, percent }`.
`percent` is `delta / previous * 100` rounded to two decimals, and is `null` when `previous` is 0.
Debt, Deposits and unallocated amounts have no business date and are not compared.

### Revenue series

`months[]` lists calendar months from oldest to newest, ending with the month of `to`. Each is
`{ month: "yyyy-MM", revenue: { gross, refunded, net }, invoiced }`; a whole month is always
counted and a month without data is 0.

### Debt breakdown

- `debt`: `invoiceCount`, `outstanding`, `overdue` and `notYetDue`, as in the summary.
- `overdue`: `days1To7`, `days8To30` and `over30Days`, by today minus the due date. An Invoice due
  today is not overdue and is in no bucket; each overdue Invoice is in exactly one bucket, so the
  buckets sum to `debt.overdue`.
- `topRooms`: at most 5 Rooms by outstanding, then by Room code, then by id, each
  `{ propertyId, propertyCode, roomId, roomCode, outstanding, invoiceCount }`.

### Errors and limits

- `400 validation_failed` with field errors: a missing `from` or `to`; `to` before `from`; a period
  longer than 366 days; `months` outside 1 to 12; more than 50 or an empty `propertyIds` entry.
- `401` without a session; `403` without `report.financial.read`; `429` over the rate limit.
- Data queries per request: summary at most 5, revenue series 1, Debt breakdown at most 2, not
  counting the statement that opens the read-only snapshot.

### Financial drilldown lists

`POST /api/v1/reports/financial/revenue/search`, `/debt/search` and `/deposits/search` list the
records behind a figure. They share the report rules: `propertyIds` is intersected with the caller's
scope before any filter, count or paging; `page` starts at 1 and `pageSize` is at most 100; rows are
sorted by Property code first, then Property id, so the rows of one Property are adjacent across pages and a client can group them, and stably with the record id as the last key, so pages never overlap. `paymentId` of a revenue row is the Payment it concerns: the row `id` for `collected` and `unallocated`, the refunded Payment for `refunded`, and `null` for `invoiced`. Each page is read in one
snapshot and returns `{ generatedAt, propertyIds, items[], totalCount, page, pageSize, outOfDate }`.
`generatedAt` in the body is optional: send the one of the summary being explained and `outOfDate`
is `true` when any of those records changed after it (a change that moved a record out of the filter
counts too), so the client can offer a refresh; the list itself always shows current data. A page
reads its rows and the Properties it shows, and counts only when the page is full: a shorter page ends the list and its size is the total. Every row carries `propertyName` beside `propertyCode`, so a client can title a Property group without a summary request.

| Route | Body | Rows |
| --- | --- | --- |
| `/revenue/search` | `propertyIds`, `from`, `to`, `kind`, `method`, `generatedAt`, paging | `kind` (`collected`, `refunded`, `invoiced`, `unallocated`), `id`, `paymentId`, `propertyId`, `propertyCode`, `propertyName`, `date`, `code`, `method`, `reference`, `counterparty`, `roomCode`, `amount` |
| `/debt/search` | `propertyIds`, `contractId`, `roomId`, `roomCode`, `overdueOnly`, `bucket`, `recipient`, `dueFrom`, `dueTo`, `minOutstanding`, `maxOutstanding`, `generatedAt`, paging | `invoiceId`, `code`, Property (`propertyId`, `propertyCode`, `propertyName`), Contract and Room, `recipientName`, `month`, `dueDate`, `total`, `paid`, `outstanding`, `settlementStatus`, `overdue`, `overdueDays` |
| `/deposits/search` | `propertyIds`, `contractId`, `roomId`, `generatedAt`, paging | `id`, Property (`propertyId`, `propertyCode`, `propertyName`), Contract (`contractStatus`), Room, `collectedOn`, `method`, `amount`, `status` |

- `/revenue/search` without `kind` lists collected Payments and refunds, newest first within each Property; `from` and
  `to` are then required, as for `invoiced`, `collected` and `refunded`. `unallocated` is a current
  snapshot, ignores the period, and lists each Payment's remaining amount. `method` keeps one payment
  method and cannot be combined with `invoiced`. For the same filters, the sum of `amount` over all
  pages equals the summary's gross, refunded, invoiced or unallocated figure.
- `counterparty` is the primary contract holder of a Payment, or the recipient of an Invoice, and is
  `null` where the caller lacks `tenant.read` (Payments) or `invoice.read` (Invoices) at that
  Property. `recipientName` of the Debt list follows `invoice.read` the same way.
- `/debt/search` lists issued Invoices with `outstanding > 0`, oldest due date first within each Property. `bucket`
  (`days_1_7`, `days_8_30`, `over_30`) keeps the overdue Invoices of that bucket, and `roomId` one
  Room, so the lists explain the Debt breakdown. Unfiltered, the sum of `outstanding` equals
  `debt.outstanding`, and of the rows with `overdue` equals `debt.overdue`.
- `/deposits/search` lists Deposits with status `held`, ended Contracts included, newest collection
  first within each Property; the sum of `amount` equals `deposits.heldTotal`.
- Errors: `400 validation_failed` for an unknown `kind`, `method` or `bucket`, a missing `from` or
  `to` where required, a page size above 100, or a non-positive page; `401`, `403` and `429` as above.
