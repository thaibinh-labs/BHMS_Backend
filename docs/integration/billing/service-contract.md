# Service and price API

The services a Property charges for and their prices. Fields are in the API reference at
`/scalar`. Errors follow the [error contract](../api-error-contract.md).

```mermaid
flowchart LR
    Service --> Series["Price series (one is default)"] --> Version["Version from a month"]
```

## Concepts

- **Service:** `electricity`, `water` or `other`. A Property has at most one electricity and one
  water service. Services are never deleted.
- **Price series:** a price list of a service, `prepaid` or `arrears`, which never changes.
- **Version:** the price from a month on, `draft`, `active` or `cancelled`. A month uses the latest
  active version that has started.

| Method | Services | Can be prepaid |
| --- | --- | --- |
| `metered_room` | electricity, water | No |
| `fixed_per_room`, `fixed_per_person` | all | Yes |
| `quantity` | other | No |
| `included`, `not_applicable` | all | Yes |

## Routes

Base: `/api/v1/properties/{propertyId}/services`. Writes need `billing.manage`, reads need
`billing.read`.

| Route | Purpose |
| --- | --- |
| `POST /` (`Idempotency-Key` required), `GET /` | Create with a default series, list |
| `PUT /{serviceId}` | Rename |
| `POST`, `PUT /{serviceId}/series...` | Add, rename or set the default series |
| `POST /{serviceId}/series/{seriesId}/versions` | Add a draft version |
| `PUT /{serviceId}/versions/{versionId}` | Change a version |
| `POST /{serviceId}/versions/{versionId}/publish`, `/cancel` | Publish or cancel |

## Rules

- Two active versions of a series cannot start in the same month.
- A version used by a finalized charge or issued invoice is locked, and a new one must start after
  the last finalized month.
- Prices are whole VND, never negative.
