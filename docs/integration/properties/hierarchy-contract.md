# Property hierarchy API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-29 (one status route per resource) |

Property, Building and Floor support their hierarchy workflows. Room create/update/lifecycle/read APIs and Room-dependent
parent deactivation guards are implemented; see the [Room contract](room-contract.md).
Business authority is MG-01 and the
[approved Stage 2 decisions](../../implementation/decisions/stage-2-entry-gate-and-decisions.md);
authorization follows [DEC-074](../access/property-authorization.md).

## Routes and schemas

| Resource | Collection route | Source |
| --- | --- | --- |
| Property | /api/v1/properties | [Properties endpoints](../../../src/Web/Endpoints/Properties.cs) |
| Building | /api/v1/properties/{propertyId}/buildings | [Buildings endpoints](../../../src/Web/Endpoints/Buildings.cs) |
| Floor | /api/v1/properties/{propertyId}/buildings/{buildingId}/floors | [Floors endpoints](../../../src/Web/Endpoints/Floors.cs) |

Each collection supports POST create (201) and GET list (200). Its item route appends the
resource-specific ID and supports GET detail and PUT update (200). PUT item/status with
`isActive`, `reason` and `version` sets the item active or inactive and returns 200; an item
already in the requested state is returned unchanged and records no audit event. Deactivation needs
every descendant inactive and activation needs active ancestors, otherwise 409
`lifecycle_conflict`. No hierarchy DELETE endpoint is implemented.
Creation returns Location for the detail route. Web-owned Request/Response records define the
exact payload; consult runtime `/openapi/v1.json` and the endpoint source before building a client.

Property creation accepts code/name and optional address/description. Building creation takes its
Property from the route; Floor creation takes its Property/Building from the route. Updates preserve
immutable codes. Floor owns optional non-negative displayOrder. Property address/description are
nullable. Resource responses include canonical status and required uint version.

## Authorization, concurrency, and errors

All routes authenticate. Property create/lifecycle requires property.create and protected Owner
global authority; Property updates and Building/Floor mutations require property.manage in context.
Reads require property.read with current capability-aware scope. Resource ancestry is checked
against persistence; route/body IDs are not authorization evidence.

Lists apply scope before search/status filters, totals, ordering, and paging. Page-number responses
follow [shared pagination](../pagination.md): defaults 1/20, maximum size 100, stable normalized
code/ID ordering. Parent/status/field validation remains in the owning use case.

Updates and lifecycle operations require the last-read uint version mapped to PostgreSQL xmin.
Lifecycle requests require a business reason. Malformed input returns 400; missing capability
returns 403; hidden and missing resources share 404; duplicate/lifecycle/concurrency conflicts
use stable 409 codes. See the [error contract](../api-error-contract.md).

All nine mutation handlers use the shared executor with one Serializable attempt. They refresh
authoritative access inside the transaction and preserve business/audit atomicity. Conflict
responses omit `currentVersion`; there is no post-rollback resource/version lookup. Clients must
reload before deliberately resubmitting. Successful DTOs contain the persisted version after commit.

Explicit stale revisions, including no-ops and lifecycle requests, produce one independent
minimized denied audit after cleanup. Recognized duplicate-key rejection does the same; raw
EF concurrency, serialization/deadlock contention, and unexpected faults do not produce denials.
Initial hidden/missing guards remain 404; database concurrency failures return 409 directly.
Denied records never copy submitted lifecycle reasons or change values.

| Resource | Duplicate reason | Explicit stale reason |
| --- | --- | --- |
| Property | `property.duplicate_code` | `property.concurrency_conflict` |
| Building | `building.duplicate_code` | `building.concurrency_conflict` |
| Floor | `floor.duplicate_code` | `floor.concurrency_conflict` |

See the [accepted execution decision](../../implementation/decisions/shared-mutation-execution.md)
and [C2 evidence](../../evidence/platform/shared-mutation-c2-evidence.md) for scope and validation.
Room-dependent descendant guards and parent-creation races have their own
[checkpoint 2.6 evidence](../../evidence/stage-2/checkpoint-2.6-room-evidence.md).
The [Stage 2 traceability checklist](../../implementation/traceability/stage-2-traceability-checklist.md)
is the acceptance ledger; the [2.5 evidence](../../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md)
records historical results, not a new test run.

## Room operations in a selected Property

Room routes use `/api/v1/properties/{propertyId}/rooms`, parallel to Building operations.
They stop at Property because Building and Floor are optional locations. Each handler verifies
Room and selected ancestor relationships within the route Property. Parent lifecycle guards
continue to reject deactivation while non-inactive Rooms remain. See the [Room contract](room-contract.md).
