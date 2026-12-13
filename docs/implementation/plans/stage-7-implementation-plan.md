# Stage 7 implementation plan: Dashboard, Reports and Search

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | MG-07 (`02-reports/dashboard-reports-nfr-specification.md`), MG-05 section 13, MG-06 section 4.2, DEC-059–DEC-066, DEC-018; DEC-096 (views, Accepted 2026-12-10), DEC-097 (Stage 7 authorized 2026-12-10); [backend strategy](backend-implementation-strategy.md); [Stage 6 plan](stage-6-implementation-plan.md) |
| Last reviewed | 2026-12-10 (all checkpoints built and run; see the [performance evidence](../../evidence/stage-7/report-performance.md)) |

Backend only. The [frontend plan](../../../../BHMS_Frontend/docs/implementation/plans/dashboard-reports-plan.md)
starts after checkpoint 2 of this plan. Everything here is read-only: no command, no stored
metric, no new business table.

## 0. Before coding

Items 0.1 and 0.2 are done on `feat/dashboard-reports` of `BHMS_Specifications` (not yet merged into `main`).

| # | Item | Why |
| --- | --- | --- |
| 0.1 | Done: MG-07 section 4.1 and DEC-096 allow extra views of the same six reports (below) | `REQ-DASH-001` and `REQ-REPORT-001` say "exactly six reports". The owner needs trends, aging and a to-do list, and none of them has a source outside those six |
| 0.2 | Done: DEC-097 authorizes Stage 7 and its checkpoints | A decision recording rules does not authorize building (`CLAUDE.md`) |
| 0.3 | Read the closest slices: `Payments/Queries/SearchDebt`, `GetDebtTotals`, `Invoices/InvoiceBalances.cs`, `Audit/Queries/GetAuditEvents` (collection scope) | New queries must look like the built ones |

**Spec amendment (MG-07 section 4.1, DEC-096).** Keep the six `ReportDefinition`s, their
sources and formulas. Add views of the same sources, each with a formula, filter, drilldown and an
acceptance scenario:

| View | Of report | Formula |
| --- | --- | --- |
| Revenue by month | `RPT-REVENUE-001` | Gross, refunded and net per calendar month of Payment and Refund date, at most 12 months |
| Invoiced in period | `RPT-REVENUE-001` | Adjusted total of issued, non-cancelled Invoices by issue date. Labelled "Đã lập hóa đơn", never revenue |
| Previous-period comparison | `RPT-REVENUE-001` | Gross, refunded, net and invoiced over the period of equal length right before, shown beside the current value. Debt, Rooms and Deposits are current snapshots, so they have no comparison |
| Overdue Debt by days | `RPT-DEBT-001` | Overdue outstanding grouped by `today - DueDate`: 1–7, 8–30, over 30 |
| Top Rooms by Debt | `RPT-DEBT-001` | Outstanding grouped by Room, largest first, at most 5 |
| Contracts ending soon | `RPT-CONTRACT-001` | Active Contracts with `PlannedEndDate` within the next 30 days |
| Unallocated Payments | `RPT-REVENUE-001` | Count and sum of non-voided Payment amount not allocated and not refunded |
| By Property and by method | Revenue, Debt, Room | The same totals grouped by Property (or Payment method) |

Out, with the reason in the amendment: occupancy trend and "vacant for N days" (Room status history
is not stored, and DEC-060 forbids simulated snapshots), profit and forecast (Future P4), meter
consumption charts (Future P2).

## 1. Working rules

The [Stage 6 rules](stage-6-implementation-plan.md#1-working-rules) apply. In addition:

| Rule | What it means here |
| --- | --- |
| Read-only | No `ITransactionalRequest`, no `[Audited]` success events (`NFR-SEC-005`). Denied access is audited by the existing behaviour |
| Derive, never store | Debt, revenue and unallocated amounts come from Invoices, Payments, allocations and refunds on every request. No summary table, no materialized view, no cache of a balance (`BR-REPORT-007`) |
| One formula, one place | A summary and its drilldown build their rows from the same filter object, so the totals reconcile (`BR-REPORT-004`, `REQ-REPORT-007`) |
| Whole VND as `long` | Sums stay `long` in SQL; no `double`, no `decimal` rounding in the report layer |
| Business date | "Today" is `BusinessCalendar.Today(timeProvider.GetUtcNow())`; period bounds are inclusive dates |
| Reuse | Capabilities `report.operational.read` and `report.financial.read` already exist with the MG-06 grants. No catalog change. Pagination, `Result`, `.resx` messages, AutoMapper profiles and `NoStoreFilter` are reused. No read rate-limit policy existed, so the reports add one, `report-read` (60 per minute per user) |
| Commits | One commit per checkpoint on a branch `feat/dashboard-reports`, same name in the three repositories. No push and no PR until the owner asks |

## 2. Problems to solve

| # | Problem | Decision |
| --- | --- | --- |
| P1 | A dashboard spans many Properties, but the existing routes carry one `propertyId`, and a request resolves only one collection scope | Cross-Property routes under `/api/v1/reports`. Operational and financial reports are separate requests (`[Authorize(report.operational.read, PropertyCollection)]` and `[Authorize(report.financial.read, PropertyCollection)]`), because `SetScope` keeps one scope per request and a Cashier has the second capability only. The browser calls both in parallel and shows each region on its own result, which also gives the independent region states the page handbook asks for |
| P2 | Selected Properties must never widen access | `ReportScope.Resolve(selectedIds, access.Scope)`: the intersection with the scope; an empty selection means the whole scope, a selection with nothing allowed returns the empty report. For global access the filter is skipped, not expanded into a list of every id |
| P3 | Summary and drilldown must agree while data changes (`NFR-DATA-001`) | Each report request runs its queries inside one read-only `RepeatableRead` transaction (a PostgreSQL snapshot), through a small `ReportReadScope`. `GeneratedAt` is read at the start of that transaction. A drilldown page carries the `generatedAt` it was opened from; the response flags `outOfDate` when newer data changed the total, and the browser offers refresh |
| P4 | Debt is derived, so it cannot be indexed as a column | Scan the issued Invoices of the scope once and compute everything in that one pass with conditional sums: outstanding, overdue, count and the three buckets together. Allocations are pre-grouped by `InvoiceId` and joined, not summed in a correlated subquery per row (the form `InvoiceBalances.Of` uses for one page of rows) |
| P5 | Query time | Section 3 |
| P6 | Money correctness | Net revenue is gross of non-voided Payments minus refunds by their own date, computed in SQL on `long`. Unit tests pin `AC-MG07-002` (1.000.000 gross, 200.000 refunded, 800.000 net) |
| P7 | Occupancy rate with a zero denominator | A pure function `OccupancyRate.Of(occupied, rentable)` returns `0` when the denominator is `0`; tested at the boundary (`AC-MG07-001`: 1 of 4 is 25%) |
| P8 | Period comparison and series edges | `ReportPeriod` validates `from <= to`, at most 366 days, at most 12 series months, and builds the previous period of equal length. Missing or inverted ranges return field-level validation errors (`NFR-USE-005`) |
| P9 | Existing code that loads rows to sum them | `GetDebtTotalsQueryHandler` does `ToListAsync` and sums in memory. Replace it with the SQL aggregate this plan adds and let both the per-Property totals and the report use it |
| P10 | Personal data in report rows | Drilldown rows use the existing display and masking rules (payer, Tenant, Contract holder); the search is the only place CCCD can match and it follows `tenant.sensitive.read` (DEC-076) |
| P11 | Heavy endpoints must not be a denial-of-service lever | Reuse a read rate-limit policy, at most 50 selected Properties, drilldown page size at most 100, series at most 12 months, `CancellationToken` end to end, command timeout of 10 s on report queries |
| P12 | Stale answers | Responses carry `Cache-Control: no-store` (`NoStoreFilter`). No server-side cache: refresh must recompute (`REQ-DASH-007`), and a cache keyed by user and scope would outlive a role change |

## 3. Query-time design

Targets are engineering budgets, not a specification SLA (`NFR-PERF-002`). Dataset for the check:
30 Properties, 1.500 Rooms, 60.000 Invoices, 120.000 Payments, 150.000 allocations, 30.000
Occupancies, generated by a repeatable seed in `tests/Infrastructure.IntegrationTests`.

| Technique | Applies to |
| --- | --- |
| Aggregate in SQL and return scalars; `AsNoTracking`, projection only, no `Include` | Every report query |
| One pass, many numbers: `GroupBy` constant or conditional `Sum(x ? v : 0)` instead of one query per metric | Room status counts, Debt totals and buckets, revenue current and previous period (both periods in one scan of Payments) |
| `propertyIds.Contains(x.PropertyId)` so Npgsql sends one array parameter (`= ANY(@ids)`) and the plan is reused | Every scoped query |
| Pre-grouped allocation sums joined to Invoices | Debt, unallocated Payments |
| Top-N in SQL (`OrderByDescending(...).Take(5)`) with a stable tiebreak on the id | Top Rooms by Debt |
| Counting queries share the filter with the page query; `COUNT(*)` only for bounded drilldowns | Drilldown lists |
| Payload size: the summary returns scalars only; series and breakdown are separate requests so the first paint is not blocked by the largest one | Dashboard |

**Query budget per request** (counted SQL commands, enforced by a test with a command interceptor):

| Request | Commands | Server time target (p95, seeded data) |
| --- | --- | --- |
| Operational summary | at most 4 (Rooms, Contracts, Occupants, expiring) | 100 ms |
| Financial summary | at most 5 (revenue both periods, invoiced, Debt, held Deposit, unallocated) | 150 ms |
| Revenue series | 1 | 100 ms |
| Debt breakdown | at most 2 (buckets, top Rooms) | 150 ms |
| Drilldown page | 2 (rows, count) | 150 ms |

**Indexes.** Existing ones that already serve the reports: Rooms `(PropertyId, Status, ...)`,
Contracts `(PropertyId, Status, StartDate)`, Invoices `(PropertyId, DueDate)`, Payments
`(PropertyId, PaymentDate)`, allocations `InvoiceId`, Deposits `(Status, CollectedOn)`. Candidates,
added in checkpoint 6 only for the queries whose `EXPLAIN (ANALYZE, BUFFERS)` misses its budget, each
with the plan before and after in the evidence file:

| Candidate | For |
| --- | --- |
| `Payments (PropertyId, PaymentDate) INCLUDE (Amount, Method) WHERE "VoidedAt" IS NULL` | Revenue summary and series as index-only scans |
| `PaymentRefunds (RefundDate) INCLUDE (PaymentId, Amount)` | A refund has no `PropertyId`; the date range is the selective part and the Payment is joined by key |
| `Invoices (PropertyId, IssueDate) WHERE "Status" = 'issued'` | Invoiced in period |
| `Contracts (PropertyId, PlannedEndDate) WHERE "Status" = 'active'` | Contracts ending soon |

A new migration adds them; a shared migration is never edited. Occupancies and Deposits have no
`PropertyId`: reports join through the Contract, whose `PropertyId` index already narrows first.

**If a budget still fails after indexes**, stop and bring the evidence to the owner. A read model
would copy balances and conflicts with `BR-REPORT-007`, so it needs its own spec decision; it is not
a silent fallback.

## 4. Checkpoints

| Order | Checkpoint | Scope | Acceptance | State |
| --- | --- | --- | --- | --- |
| 1 | Read foundation | `ReportScope`, `ReportPeriod`, `ReportReadScope`, `OccupancyRate`, the seeded benchmark dataset, the query-budget test helper, SQL Debt aggregate replacing the in-memory totals | Unit tests for P7 and P8; existing Debt tests still pass | Done |
| 2 | Operational reports | Summary (Rooms by status, rate, active Contracts, ending soon, current Occupants) and drilldown lists | `AC-MG07-001`, `004` (operational part), `005` | Done |
| 3 | Financial reports | Summary with previous period (revenue, invoiced, Debt, held Deposit, unallocated), revenue by month, Debt breakdown (buckets, top Rooms), by Property and by method | `AC-MG07-002`, `003`, `004` (Deposit), `005` | Done |
| 4 | Financial drilldown | Revenue and refund rows, multi-Property Debt list built on `DebtFilter`, Deposit list, `outOfDate` flag | Reconciliation test: the sum of all pages equals the summary | Done |
| 5 | Cross-module search | `POST /api/v1/search`, grouped by Room, Tenant, Contract, Invoice and Debt state; masking and `SensitiveSearch` rate limit reused | `AC-MG07-006` | Done |
| 6 | Performance gate | Run the benchmark, read the plans, add only the indexes that are needed, write the evidence | Every budget of section 3 met, or the owner informed | Done; four budgets at 30 Properties reported to the owner |

Checkpoints 2 and 3 can ship to the frontend as soon as each is done; the contract file is written
with the checkpoint.

## 5. Checkpoint details

Module folders: `src/Application/Reports/{Operational,Financial,Search}` and
`src/Application/Reports/Common` (scope, period, read scope); endpoints `Reports.cs` and `Search.cs`
in `src/Web/Endpoints`; contract docs in `docs/integration/reports/`.

### 5.1. Routes

| Route | Capability | Body (all optional unless noted) |
| --- | --- | --- |
| `POST /api/v1/reports/operational/summary` | `report.operational.read` | `propertyIds` |
| `POST /api/v1/reports/operational/{rooms,contracts,occupants}/search` | same | `propertyIds`, filters, `page`, `pageSize` |
| `POST /api/v1/reports/financial/summary` | `report.financial.read` | `propertyIds`, `from`, `to` (required), `compare` |
| `POST /api/v1/reports/financial/revenue-series` | same | `propertyIds`, `months` (1–12, default 6), `to` (default today) |
| `POST /api/v1/reports/financial/debt-breakdown` | same | `propertyIds` |
| `POST /api/v1/reports/financial/{revenue,debt,deposits}/search` | same | `propertyIds`, filters, `page`, `pageSize`, `generatedAt` |
| `POST /api/v1/search` | any domain read capability | `term`, `kinds` |

Every response returns `generatedAt` and the applied filters (the intersected Property ids). A
Cashier on an operational route gets `403` with no aggregate (`AC-MG07-005`).

### 5.2. Tests

- **Domain/Application unit:** `OccupancyRate`, `ReportPeriod` (inverted range, 12-month cap, previous
  period), bucket boundaries (7, 8, 30, 31 days), net revenue arithmetic.
- **Application functional (real PostgreSQL):** each acceptance scenario; scope intersection (a
  selected Property outside the scope is dropped); voided Payment excluded; cancelled and draft
  Invoices excluded from Debt; held Deposit of an ended Contract counted and never netted against
  Debt; reconciliation of summary and drilldown.
- **Web functional:** Cashier denied on operational routes and allowed on financial ones; Manager
  sees both; `no-store` header; validation errors by field.
- **Infrastructure integration:** the query-budget test (command count per request) and the
  seeded benchmark that prints timings and plans for the evidence file.

## 6. Documentation

`docs/integration/reports/report-contract.md` and `search-contract.md` (routes, bodies, errors,
`generatedAt`, `outOfDate`), `docs/evidence/stage-7/` for the plans and timings, an entry in
[`docs/README.md`](../../README.md), and the Stage 7 row of the
[strategy](backend-implementation-strategy.md) once the work is authorized.

## 7. Open decisions

| # | Question | Default if not decided |
| --- | --- | --- |
| 1 | Show a "collected over invoiced" percentage? Payments in a month include old Invoices, so it can pass 100% and mislead | Show the two bars side by side with no percentage |
| 2 | Contracts-ending window and bucket edges (30 days; 1–7, 8–30, over 30) | As written above, kept in one constants class |
| 3 | Is a Property with no role for the report capability silently dropped, or an error? | Dropped from the intersection, as `BR-REPORT-003` says |
