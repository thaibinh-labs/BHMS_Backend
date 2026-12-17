# Property, Building and Floor API

Request and response fields are in the API reference at `/scalar`. This page holds the rules.
Errors follow the [error contract](../api-error-contract.md).

## Routes

| Resource | Route |
| --- | --- |
| Property | `/api/v1/properties` |
| Building | `/api/v1/properties/{propertyId}/buildings` |
| Floor | `/api/v1/properties/{propertyId}/buildings/{buildingId}/floors` |

Each supports create, list, detail, update and `PUT {id}/status` with `isActive`, `reason` and
`version`. Nothing is deleted. Rooms are in the [Room page](room-contract.md).

## Rules

- Creating or deactivating a Property needs `property.create`, which only the Owner has. Other
  changes need `property.manage`, and reads need `property.read`.
- Codes cannot be changed.
- Deactivation needs every child inactive; activation needs active parents. Otherwise
  `409 lifecycle_conflict`.
- Updates send the last-read `version`. A stale one returns `409 concurrency_conflict`; reload
  before trying again.
- Lists are [paged](../pagination.md) and ordered by code.
