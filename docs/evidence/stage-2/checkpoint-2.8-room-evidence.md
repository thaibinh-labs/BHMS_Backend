# Checkpoint 2.8 Room read evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Properties / backend engineering |
| Authority | [Stage 2 traceability](../../implementation/traceability/stage-2-traceability-checklist.md); [Room contract](../../integration/properties/room-contract.md) |
| Last reviewed | 2026-10-20 (local implementation and executable verification) |

## Execution and implementation

The focused PostgreSQL read run passed all 11 `RoomReadTests` on 2026-10-20. Final consolidated
checks are recorded in [2.9 evidence](checkpoint-2.9-release-evidence.md).

Collection scope is capability-aware before filters/count/page. The composable joined query uses
optional Building/Floor left joins and no-tracking projections. A first projection attempt exposed
an EF translation failure; member initialization fixed composition before SQL count/order/page.
The passing tests execute both direct handlers and HTTP routes against PostgreSQL, including Money
conversion, canonical states, normalized code search and optional locations.

## Traceability

| Rows | Passing production-path tests |
| --- | --- |
| S2-28-01–02 | `CollectionAndDetailShouldApplyContextualReadCapabilityWithoutLeakingCounts` for Manager, Cashier and a property-local custom reader; Owner sees both Properties |
| S2-28-03–04 | `FiltersPagingAndSqlProjectionShouldPreserveLocationAvailabilityAndUnavailableExtensions`: individual/combined filters, exact case-sensitive type labels and cross-Property page traversal |
| S2-28-05 | availableOnly excludes inactive, pending and occupied persisted test states; contradictory status yields zero rows |
| S2-28-06 | Direct, Building-only and nested Rooms participate in list/detail SQL projections with optional location labels |
| S2-28-07 | Missing/hidden detail uses 404 without disclosing authoritative parent IDs; hidden/unknown collection filters return zero scoped totals |
| S2-28-08 | `InvalidFiltersShouldReturnSafeValidationProblems`: page/size/offset, invalid status, empty/malformed IDs and malformed boolean |
| S2-28-09 | Same projection test verifies no tracked Room entities, null currentOccupantCount, absent downstream collections and no read audit writes |

The previously deferred availability-search clause of AC-MG01-001 is now covered by availableOnly
production reads. Pending/occupied rows are test fixtures for read/guard contracts; MG-02/MG-03
production transitions and dependencies remain unimplemented. Count/page reads do not promise a
single database snapshot; frontend/deployment acceptance and benchmarks were not run.
