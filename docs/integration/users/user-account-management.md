# User account API

The Owner manages accounts; users change their own password. Fields are in the API reference at
`/scalar`. Errors follow the [error contract](../api-error-contract.md).

## Routes

| Route | Purpose |
| --- | --- |
| `POST /api/v1/users` | Create an account with its roles |
| `GET /api/v1/users/{userId}` | Account detail |
| `PUT /api/v1/users/{userId}` | Change the display name |
| `PUT /api/v1/users/{userId}/status` | Activate or deactivate |
| `POST /api/v1/users/{userId}/reset-password` | Owner sets a new password |
| `POST /api/v1/users/change-password` | Change your own password |

Access and role changes are in [property access](../access/property-authorization.md).

## Rules

- Account routes are Owner only.
- The login is an email, unique ignoring case, and cannot be changed.
- An Owner has no Property roles. Staff need at least one, as `Manager` or `CashierAccountant`, at
  an active Property.
- Changes send `accessVersion`. A stale one returns `409 concurrency_conflict`; reload first.
- Nobody deactivates themselves, and one active Owner always remains.
- Status, password and access changes end the user's sessions. A name change does not.
- A password reset does not reactivate an account.
- Accounts are never deleted.

## Audit

Each change writes an `identity.user.*` event. Passwords, hashes and tokens are never stored or
logged.
