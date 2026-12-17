# Tenant API

Tenant profiles, their links to Properties and identity document files. Request and response fields,
formats and lengths are in the API reference at `/scalar`. This page holds the rules. Errors follow
the [error contract](../api-error-contract.md).

## Basics

- A Tenant is one person across the whole system, separate from Rooms and Contracts.
- A **link** says the Tenant is prepared at a Property. It does not mean they live there. Ended
  links are kept.
- A Tenant is readable only at a Property with an active link. Elsewhere it returns 404.
- A **shared** Tenant has been linked to more than one Property. Only the Owner can change it.

## Sensitive fields

`dateOfBirth`, `permanentAddress`, `identityDocument` and the document files are sensitive. Reading
or writing them also needs `tenant.sensitive.read`. A caller without it does not receive those
keys at all. Sending a value for one returns 403; on update, send `null` to keep the stored value.

## Routes

Base: `/api/v1/properties/{propertyId}/tenants`

| Route | Purpose | Needs |
| --- | --- | --- |
| `POST /` | Create (`Idempotency-Key` required) | `tenant.manage` |
| `POST /search` | Search by name, phone or document number | `tenant.read` |
| `GET /{tenantId}` | Profile | `tenant.read` |
| `PUT /{tenantId}` | Replace the profile, with `version` and `reason` | `tenant.manage` |
| `PUT /{tenantId}/status` | Activate or deactivate | `tenant.manage` |
| `POST /{tenantId}/link` | Link to this Property | Owner |
| `POST /{tenantId}/end-link` | End the link | `tenant.manage` |
| `GET /{tenantId}/contract-roles`, `/occupancies` | History at this Property | `tenant.read` and `contract.read` |
| `PUT`, `GET`, `DELETE /{tenantId}/attachments/{side}` | Document files | see Files |
| `POST /api/v1/tenants/search` | Search all Tenants | Owner |

## Rules

- A document number is unique in the whole system. A duplicate returns `409 duplicate_resource`
  without saying who has it.
- Phone and email are not unique. The client searches by phone before create to warn about
  possible duplicates.
- Name search ignores Vietnamese accents and case. Criteria travel in the body so personal data
  stays out of URLs and logs.
- A create response holds only `id`, `propertyId` and `version`.
- The last active link cannot be ended, nor the link of a participant in an unfinished or active
  Contract.
- A Tenant in an active Contract or stay cannot be deactivated.
- The primary holder of an unfinished or active Contract must keep a phone or an email.
- A stale `version` returns `409 concurrency_conflict`.

## Files

One `front` and one `back` file per identity document, up to 5 MB each: images or PDF, checked from
the file content. Writing needs `tenant.manage` and `tenant.sensitive.read`; reading needs
`tenant.sensitive.read`. Files are private and downloaded as attachments. Changing or removing the
document deletes both files.

## Audit and limits

Changes write `tenant.*` audit events with the changed field names, never their values. A replaced
document number is the exception, visible only to sensitive readers.

| Operation | Limit per user per minute |
| --- | --- |
| Create | 20 |
| Search | 120 |
| File upload | 20, shared with Contract files |

Create is limited because a duplicate number reveals that a hidden Tenant exists. See
[rate limiting](../../architecture/rate-limiting.md).
