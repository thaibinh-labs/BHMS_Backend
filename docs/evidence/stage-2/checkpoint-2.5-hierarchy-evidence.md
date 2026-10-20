# Checkpoint 2.5 hierarchy implementation and evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

## Boundary

Building and Floor are optional hierarchy nodes. DEC-074 contextual role/grant access is authoritative.
Room persistence and Room-dependent descendant evidence belong to Checkpoint 2.6.

## Building slice

Implemented domain invariants, nested authenticated CRUD/lifecycle routes, scoped reads, serializable
authorization/parent checks, xmin concurrency, atomic/minimized audits, and Property's active-Building guard.
Migration: `20261002032811_BuildingHierarchy`. Reviewed SQL creates only Buildings and extends lifecycle audit checks.

Release outputs isolate verification from the running Debug Web host. Focused checks:

- Domain Building tests: 6 passed.
- Application Building command tests: 4 passed.
- Web Building route tests: 1 passed.
- PostgreSQL Building HTTP tests: 6 passed.
- PostgreSQL direct Building constraint tests: 1 passed.
- Coordinated Property-deactivation/Building-creation race: 1 passed.
- Build: 0 warnings/errors; EF pending-model check: no changes; migration SQL and diff reviewed.

The race exposed a failed Serializable COMMIT already completed by PostgreSQL. The transaction adapter
now preserves SQLSTATE 40001 instead of masking it with a second rollback; no business retry was added.

## Floor slice

Implemented Floor's required Property/Building relationship, immutable code/parents, optional non-negative
display order, scoped list/detail/update/lifecycle, active-ancestor checks, and atomic lifecycle snapshots.
Migration: `20261002034222_FloorHierarchy`. Composite restrictive keys reject cross-Property branches.
Building deactivation now checks active Floors; Property deactivation checks active Buildings and Floors,
including the direct-database case of an active Floor beneath an inactive Building.

Building collection: `/api/v1/properties/{propertyId}/buildings`.
Floor collection: `/api/v1/properties/{propertyId}/buildings/{buildingId}/floors`.
Each exposes POST/GET collection, GET/PUT detail, and POST deactivate/reactivate; no DELETE.
Commands require contextual `property.manage`; reads require contextual `property.read`.
Route context is checked against authoritative parents; body fields cannot replace those identities.
Lists filter code/name/status, count only the selected authorized branch, and use normalized-code/ID
ordering with page defaults 1/20 and maximum size 100.

Create returns 201/Location and an explicit DTO. Update/lifecycle returns 200/current xmin version.
Invalid fields use 400; missing/hidden/wrong-branch resources use 404; insufficient capability uses 403.
Named duplicates, invalid lifecycle/ancestors, and stale/Serializable conflicts use the existing stable
409 codes. Serialization translation covers transaction reads, writes, and commit; no automatic retry.

## Verified gate — 2026-10-02

`dotnet build BHMS_Backend.slnx -c Release --no-restore`: 0 warnings, 0 errors.
Projects were run sequentially using `dotnet test tests/<project> -c Release --no-restore --no-build`:

| Project | Passed | Failed / skipped |
|---|---:|---:|
| Domain.UnitTests | 28 | 0 / 0 |
| Application.UnitTests | 37 | 0 / 0 |
| Infrastructure.UnitTests | 12 | 0 / 0 |
| Web.FunctionalTests | 26 | 0 / 0 |
| Application.FunctionalTests | 80 | 0 / 0 |
| Infrastructure.IntegrationTests | 10 | 0 / 0 |
| **Total** | **193** | **0 / 0** |

The first complete gate had 79 Application functional tests; adding the explicit hierarchy OpenAPI test
then rerunning the complete Application functional suite produced the final 80 above. Other suites
needed no behavior changes after their successful runs.

PostgreSQL-backed evidence includes duplicate creation races, both coordinated ancestor-deactivation/
child-creation races, contextual custom Roles and individual grants, missing-capability/out-of-scope
denials for every mutation, stale versions (including no-op updates), and rollback after both business
and success-audit records reached PostgreSQL for all eight Building/Floor mutations.
Web-host restart preserves hierarchy identity/version and Identity records with idempotent seeding.
Infrastructure tests independently apply migrations twice to an empty database and upgrade an isolated
pre-2.5 database while preserving Property/Identity records. Direct SQL proves checks, required Building,
composite branch validity, restrictive deletion, uniqueness, and lifecycle snapshot enforcement.

EF `migrations has-pending-model-changes` with Release/no-build reports no changes.
Reviewed SQL includes separate Building/Floor migrations, restrictive FKs, named checks/indexes, no
physical xmin column, and no Room table. Generated SQL remains in ignored artifacts; migration sources,
designers and final snapshot are committed together. Diff review found no unrelated changes or secrets.

## Traceability mapping and remaining evidence

| Checklist | Executable evidence |
|---|---|
| S2-25-01 | BuildingTests, FloorTests; BuildingCommandTests, FloorCommandTests |
| S2-25-02 / 05 | BuildingHierarchyTests: Manager CRUD, stale update/no-op update/lifecycle |
| S2-25-03 | BuildingHierarchyTests: normalized duplicates within/across Properties and race |
| S2-25-04 | BuildingHierarchyTests: missing/inactive/cross-scope parent; BuildingPersistenceTests |
| S2-25-06 — partial | FloorHierarchyTests: active Floor blocks Building; BuildingHierarchyTests: inactive Property blocks reactivation |
| S2-25-07 | FloorHierarchyTests: scoped Manager CRUD with authoritative parents |
| S2-25-08 | FloorHierarchyTests: normalized duplicates within/across Buildings and race |
| S2-25-09 | FloorHierarchyTests: missing Building/wrong branches; FloorPersistenceTests: composite/required keys |
| S2-25-10 | HierarchyAuthorizationTests plus BuildingHierarchyTests/FloorHierarchyTests: contextual Roles/grants and non-disclosure |
| S2-25-11 — partial | FloorHierarchyTests: stale versions and inactive-ancestor guards |
| S2-25-12 | BuildingHierarchyTests/FloorHierarchyTests: success/denied audits; BuildingRollbackTests and all Floor rollback cases |
| S2-25-13 | BuildingRouteTests, FloorRouteTests, HierarchyOpenApiTests |
| S2-24-04 / 05 / 08 — partial | Active Building/Floor guards, both HierarchyConcurrencyTests, minimized descendant-denial audits |

Current-schema Checkpoint 2.5 implementation is delivered. S2-25-06/11 and S2-24-04/05/08 remain
open for direct/nested active Room descendants and Room-related races in Checkpoint 2.6.
AC-MG01-002 remains setup evidence until CreateRoom exists. No Room/Contract/Occupancy/Meter placeholders
or downstream completion claims were added.
