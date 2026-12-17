# Search API

One read-only search across rooms, tenants, contracts, invoices and debt. Request and response
fields are in the API reference at `/scalar`. This page holds the rules.

## Route

`POST /api/v1/search`, rate limited as `sensitive-search`. The term may be a phone or document
number, so it travels only in the body and is never logged or echoed. It needs 2 to 100
characters. Results come in groups by kind, up to 25 per group (default 10), exact code matches
first.

## What matches

| Kind | Matched on | Needs at the Property |
| --- | --- | --- |
| `room` | Room code | `report.operational.read` |
| `contract` | Contract code | `contract.read` |
| `invoice` | Invoice code | `invoice.read` |
| `debt` | Unpaid invoices, by code or recipient name | `invoice.read` |
| `tenant` | Name (accents ignored) or phone | `tenant.read` |
| `tenant` | Exact document number | `tenant.sensitive.read` |

`debtState` narrows the debt group to `overdue`, `unpaid` or `partially_paid`.

## Permissions and privacy

- Each kind searches only Properties where the caller has its permission. Anything outside looks
  the same as not existing.
- Kinds the caller cannot read are listed in `deniedKinds`; if all are denied the response is 403.
- `canSearchDocumentNumber` says whether document number search works for this caller.
- A Tenant result shows name, status and phone only. The phone is masked except its last three
  digits, unless the caller can read sensitive data or the Tenant holds a current Contract at a
  Property the caller reads.
