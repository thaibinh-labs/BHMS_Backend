# Meter API

Request and response fields are in the API reference at `/scalar`. This page holds the rules.
Errors follow the [error contract](../api-error-contract.md).

## Routes

Base: `/api/v1/properties/{propertyId}/meters`. Writes need `billing.manage`, reads need
`billing.read`.

| Route | Purpose |
| --- | --- |
| `POST /` (`Idempotency-Key` required) | Create with the first reading |
| `POST /search`, `GET /{meterId}` | List and detail with readings |
| `PUT /{meterId}` | Change code, serial or note |
| `PUT /{meterId}/status` | Stop or resume, with a reason |
| `POST /{meterId}/replace` | Replace with a new Meter |

## Rules

- A Meter measures `electricity` (kWh) or `water` (m³) for one Room, which never changes.
- A Room has at most one active Meter per utility.
- The code is unique in the Property; a serial is unique among active Meters.
- A reading is a whole number, not in the future and not below the previous one.
- Replacing records the old Meter's final reading and the new one's first reading on the same date.
  A `replaced` Meter cannot be resumed.
- A Meter cannot be stopped while an open billing period still needs its reading.
- Audit events never contain reading values.
