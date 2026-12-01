# Service and price API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-04 specification](../../../../BHMS_Specifications/01-domain/meter-service-specification.md) sections 13.3 and 13.7; DEC-088, DEC-089 and DEC-091 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); [Stage 5 plan](../../implementation/plans/stage-5-implementation-plan.md) |
| Last reviewed | 2026-11-30 (slice D implemented: services, price series and versions) |

Covers the services a Property charges for, their price series and the versions of each series.
Contracts use the default series until an assignment in the
[Contract service contract](contract-service-contract.md) picks another one.
Errors follow the [Problem Details contract](../api-error-contract.md).

## Concepts

- **Service:** `electricity`, `water` or `other`. A Property has at most one electricity and one
  water service; other services are unlimited (DEC-091). A service is never deleted; a
  `not_applicable` version stops it from a month.
- **Price series:** one price list of a service. Creating a service creates its default series;
  exactly one series of a service is the default, and Contracts without their own assignment use
  it. A series has a `timing`, `prepaid` or `arrears`, that never changes.
- **Version:** the price of a series from a start month (`YYYY-MM`) on, with no end. A period uses
  the `active` version with the latest start month not after it. Status is `draft`, `active` or
  `cancelled`. Two active versions of a series never start in the same month.
- **Methods (P1):**

| Method | Price | Services | Prepaid allowed |
| --- | --- | --- | --- |
| `metered_room` | `unitPrice` per kWh or m3 of the Room Meter | electricity, water | No |
| `fixed_per_room` | `fixedAmount` per month | all | Yes |
| `fixed_per_person` | `fixedAmount` per person per month | all | Yes |
| `quantity` | `unitPrice` per recorded unit | other | No |
| `included` | none; a zero charge with an explanation | all | Yes |
| `not_applicable` | none; no charge | all | Yes |

  Master Meters, tiered prices and free allowances are outside P1 (DEC-091). Prices are whole VND
  and never negative.
- **Lock on first use:** a version stays editable until a finalized charge or an issued prepaid
  line uses it (DEC-088); then it is `409 lifecycle_conflict` to change or cancel. A version
  can only start after the last month with finalized charges of its series.

## Capabilities

| Route | Needs |
| --- | --- |
| Every write | `billing.manage` (Owner and Manager) |
| List | `billing.read` (Owner, Manager and Cashier) |

## Routes

Base: `/api/v1/properties/{propertyId}/services`. A service, series or version of another
Property, or a series or version of another service, returns `404 resource_not_found`. Every
write returns `{ id, serviceId, version }`: the id and version of what it created or changed.

| Method and path | Purpose | Success |
| --- | --- | --- |
| `POST /` | Create a service with its default series | `201` |
| `GET /` | List services with series and versions | `200` |
| `PUT /{serviceId}` | Rename a service | `200` |
| `POST /{serviceId}/series` | Add a series | `201` |
| `PUT /{serviceId}/series/{seriesId}` | Rename a series | `200` |
| `POST /{serviceId}/series/{seriesId}/default` | Make a series the default | `200` |
| `POST /{serviceId}/series/{seriesId}/versions` | Add a draft version | `201` |
| `PUT /{serviceId}/versions/{versionId}` | Change a draft or active version | `200` |
| `POST /{serviceId}/versions/{versionId}/publish` | Publish a draft version | `200` |
| `POST /{serviceId}/versions/{versionId}/cancel` | Cancel an active version | `200` |

### Create a service

`Idempotency-Key` is required (DEC-080). Body: `code` (unique in the Property,
case-insensitive), `name` (up to 100 characters), `category`, `seriesName` and `timing` of the
default series. A second electricity or water service is `409 duplicate_resource`.

`initialPrice` is optional: `startMonth`, `method`, and `unitPrice` or `fixedAmount` as the method
needs. It adds the first version of the default series, already `active`, in the same
transaction, so a new service can be charged without a separate add and publish. The new series
has no other version and no finalized charge, so neither the start-month nor the lock check
applies. `not_applicable`, or a method that does not fit the service or timing, is `400` on
`Method`; a price that does not fit the method is `400` on `InitialPrice.UnitPrice`. The audit
event of the creation then also records the series, start month, method and price.

### Series

Add: `name`, `timing`. Rename: `name`, `version`. Default: `version` of the series that becomes
the default; the previous default stops being it in the same transaction. Asking for the current
default or the current name changes nothing and records no audit.

### Versions

Add: `startMonth`, `method`, `unitPrice`, `fixedAmount`, `note` (up to 500 characters). Change:
the same fields plus `version` and, for an active version, `reason`.

| Check | Error |
| --- | --- |
| `startMonth` not `YYYY-MM` | `400` on `StartMonth` |
| The method does not fit the service or the series timing | `400` on `Method` |
| A price that does not fit the method | `400` on `UnitPrice` |
| Changing an active version without `reason` | `400` on `Reason` |
| Publishing, or changing an active version, into a month another active version starts | `409 lifecycle_conflict` |
| Publishing a version that is not a draft, cancelling one that is not active, changing a cancelled one | `409 lifecycle_conflict` |

### List

Services by code, each with `id`, `code`, `name`, `category`, `version` and `series`: default
first, then by name, each with `id`, `name`, `timing`, `isDefault`, `version` and `versions`
(latest start month first, cancelled ones included) with `id`, `startMonth`, `method`,
`unitPrice`, `fixedAmount`, `note`, `status` and `version`.

## Audit

Every change is recorded on its service (resource `Service`).

| Action | Recorded |
| --- | --- |
| `service.create` | `Code`, `Category` |
| `service.update` | `Name` |
| `service.series_create`, `service.series_update`, `service.series_default_set` | `Series` (name) |
| `service.version_create`, `service.version_update` | `Series`, `StartMonth`, `Method`, `Price`; the reason when one is given |
| `service.version_publish`, `service.version_cancel` | `Series`, `StartMonth`; the cancel reason |
