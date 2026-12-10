# Report API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | MG-07 (`02-reports/dashboard-reports-nfr-specification.md`); DEC-096 and DEC-097 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 7 plan](../../implementation/plans/stage-7-implementation-plan.md) |
| Last reviewed | 2026-12-10 (operational reports implemented; domain, unit, PostgreSQL and web tests run for this contract) |

Covers the operational reports: a summary and three drilldown lists. Financial reports are
documented when they are built. Errors follow the [Problem Details contract](../api-error-contract.md);
paging follows [pagination](../pagination.md). Every report is read-only, derives its figures on
each request and sends `Cache-Control: no-store`.

## Concepts

- **Scope:** a report reads the Properties the caller can reach with `report.operational.read`.
  `propertyIds` narrows that set and never widens it: a Property outside the caller's reach is
  dropped without an error, and a selection with nothing left returns zeros and empty lists, not an
  error. An empty or missing `propertyIds` means every Property in reach. At most 50 ids.
- **Applied Properties:** every response returns `propertyIds`, the Properties actually read. For
  a caller with global access and no selection it lists every Property.
- **Snapshot:** all queries of one request run in one read-only snapshot, and `generatedAt` is the
  time that snapshot was taken. A summary figure and a drilldown total for the same filters agree
  when their data has not changed in between.
- **Business date:** "today" is the Asia/Ho_Chi_Minh date at `generatedAt`.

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
| Contracts | `roomId`, `startFrom`, `startTo`, `endingSoon` | Planned end date (none last), Property code, Contract code | `activeContracts`, or `contractsEndingSoon` with `endingSoon=true` |
| Occupants | `roomId` | Property code, Room code, Tenant name | `currentOccupants` |

Room rows: `id`, `propertyId`, `propertyCode`, `propertyName`, `code`, `buildingCode`,
`buildingName`, `floorCode`, `floorName`, `typeLabel`, `capacity`, `status`,
`currentOccupantCount`.

Contract rows: `id`, `propertyId`, `propertyCode`, `code`, `roomId`, `roomCode`, `holderName`,
`startDate`, `plannedEndDate`, `status`. `holderName` is `null` for a Property where the caller
cannot manage Contracts.

Occupant rows: `id`, `propertyId`, `propertyCode`, `tenantId`, `tenantName`, `tenantPhone`,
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
