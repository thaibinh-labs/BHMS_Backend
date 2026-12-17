# Property access

Who can do what, per Property. Routes are declared in
[AccessAdministration](../../../src/Web/Endpoints/AccessAdministration.cs).

## Roles

| Role | Scope |
| --- | --- |
| Owner | Every Property, every capability |
| Manager | The Properties where assigned |
| Cashier/Accountant | The Properties where assigned |

- Capabilities per role are fixed in `CapabilityCatalog`. There are no custom roles or individual
  grants.
- At a Property, staff have the capabilities of their role there, and nothing carries over from
  another Property.
- Only the Owner manages accounts and roles. Nobody changes their own access.
- An active staff account keeps at least one Property, and one active Owner always remains.
- An access change ends that user's sessions.

## Routes

| Route | Purpose |
| --- | --- |
| `GET /api/v1/users/me` | Current user and global capabilities |
| `GET /api/v1/properties/{propertyId}/access` | The current user's role and capabilities there |
| `GET /api/v1/users` | Accounts, optionally the members of one Property (Owner) |
| `PUT /api/v1/users/{userId}/access` | Replace Owner flag and assignments, with `accessVersion` (Owner) |
| `GET /api/v1/roles` | The assignable roles and their capabilities (Owner) |

## Requests

Property routes name the Property in the URL. A missing or hidden Property returns 404, and a
visible one without the capability returns 403. Lists apply scope before filtering and counting.

For repairing access data see
[authorization maintenance](../../operations/property-authorization-maintenance.md).
