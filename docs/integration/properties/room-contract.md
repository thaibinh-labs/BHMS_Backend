# Room API

Request and response fields are in the API reference at `/scalar`. This page holds the rules.
Errors follow the [error contract](../api-error-contract.md).

## Routes

Base: `/api/v1/properties/{propertyId}/rooms`. There is no route that lists Rooms across Properties.

| Route | Purpose | Needs |
| --- | --- | --- |
| `GET /`, `GET /{roomId}` | List and detail | `property.read` |
| `POST /` | Create | `property.manage` |
| `PUT /{roomId}` | Replace the editable fields, with `version` | `property.manage` |
| `PUT /{roomId}/status` | Activate or deactivate, with `reason` and `version` | `property.manage` |

## Rules

- A Room belongs to a Property. It names both a Building and a Floor, or neither.
- The code is unique within the Property (ignoring case) and cannot be changed.
- A new Room is `available` or `inactive`. `pending_move_in` and `occupied` are set only by
  Contracts.
- Its Building and Floor must be active.
- Only an `available` Room can be deactivated, and only an `inactive` one reactivated.
- Rent on the Room is the price for new Contracts. Changing it never changes existing ones.
- `currentOccupantCount` is counted from active stays.
- A Property, Building or Floor cannot be deactivated while it has a Room that is not `inactive`.
- A Room of another Property returns 404.

List filters are `buildingId`, `floorId`, `independentOnly` (no location), `typeLabel`, `status`,
`availableOnly` and `search` on the code.
