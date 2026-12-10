# Search API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | MG-07 (`02-reports/dashboard-reports-nfr-specification.md`, `REQ-SEARCH-001`–`007`, `BR-SEARCH-001`–`006`, `WF-SEARCH-001`, `AC-MG07-006`); DEC-065 and DEC-076 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md); MG-06 section 4.2; [Stage 7 plan](../../implementation/plans/stage-7-implementation-plan.md) |
| Last reviewed | 2026-12-10 (search implemented; unit, PostgreSQL and web tests run for this contract) |

One read-only route searches the resources the caller may read and returns them grouped by kind.
Errors follow the [Problem Details contract](../api-error-contract.md). Every response sends
`Cache-Control: no-store`.

## Route

`POST /api/v1/search`, in the `sensitive-search` rate limit (the policy of the Tenant search). The
term can be a phone or a document number, so it travels in the JSON body only: never in a URL,
a header or a log. A `GET` with a query string is not routed.

| Field | Type | Meaning |
| --- | --- | --- |
| `term` | string, required | 2 to 100 characters after trimming, no control characters |
| `kinds` | string[], optional | Any of `room`, `tenant`, `contract`, `invoice`, `debt`, each once; default all five |
| `pageSize` | integer, optional | 1 to 25, default 10; applies to each group |
| `debtState` | string, optional | `overdue`, `unpaid` or `partially_paid`; narrows the `debt` group only |

Invalid input returns `400` with field errors on `term`, `kinds`, `pageSize` or `debtState`. The
error never repeats the term. Vehicle plates and criteria of later modules are not offered: an
unknown `kind` is a validation error.

## What each kind matches

Matching is case-insensitive. Code terms also ignore leading, trailing and repeated whitespace;
the stored code is never changed.

| Kind | Matched against | Rule | Needs, at each Property |
| --- | --- | --- | --- |
| `room` | Room code | exact or contains | `report.operational.read` |
| `contract` | Contract code | exact or contains | `contract.read` |
| `invoice` | Invoice code (drafts have none) | exact or contains | `invoice.read` |
| `debt` | issued Invoices that still owe money, by Invoice, Contract or Room code, or recipient name | contains; name is accent-insensitive | `invoice.read` |
| `tenant` | full name | accent- and case-insensitive contains, as the Tenant search | `tenant.read` |
| `tenant` | phone | contains on the normalized digits, when the term is phone-shaped (digits, `+`, spaces, `-`, `.`, parentheses) with at least 3 digits | `tenant.read` |
| `tenant` | identity document number | exact on the normalized number | `tenant.sensitive.read` |

A match on a code reports `isExactMatch` when the whole code equals the term; exact matches sort
first. Debt uses the current allocations and due date on every request: nothing is stored or
cached. A `debt` row is an Invoice with `outstanding > 0`; `state` is `unpaid` or
`partially_paid`, and `isOverdue` is true when the due date is before the business date.

## Scope and permissions

- Every kind reads only the Properties where the caller holds the capability of that kind. The
  Owner reads every Property; a Manager the assigned ones. A Cashier/Accountant has no `room`
  access, and sees Contracts only by code (no holder name), Invoices, Debt and Tenants with the
  fields below.
- The scope is applied in SQL before matching, counting and paging, so `totalCount` counts only
  resources in scope.
- A resource outside the scope is absent from the response exactly as a nonexistent one is: the
  same groups, counts and shape. Opening its detail returns the module's usual `404`.
- A kind the caller cannot read at any Property is not searched and is listed in `deniedKinds`. If
  every requested kind is denied, or the caller reads no Property, the response is `403`.
- A document number matches only at Properties where the caller holds `tenant.sensitive.read`.
  `canSearchDocumentNumber` tells the client whether that is any Property; without it a document
  number term finds nothing and nothing says whether the number exists.

## Response

```json
{
  "generatedAt": "2026-12-10T03:00:00+00:00",
  "groups": [
    {
      "kind": "tenant",
      "totalCount": 1,
      "items": [
        {
          "kind": "tenant",
          "id": "…",
          "propertyId": "…",
          "propertyCode": "A",
          "code": "Nguyễn Văn An",
          "title": "Nguyễn Văn An",
          "roomCode": null,
          "state": "active",
          "matchedOn": "phone",
          "isExactMatch": true,
          "phone": "0901 234 567",
          "isOverdue": null,
          "outstanding": null,
          "dueDate": null
        }
      ]
    }
  ],
  "deniedKinds": ["room"],
  "canSearchDocumentNumber": false
}
```

Groups appear in the order `room`, `tenant`, `contract`, `invoice`, `debt`, only for the searched
kinds the caller may read; a group with no match has `totalCount: 0` and no items, which is an
empty state and not an error. The term is never echoed.

| Field | Meaning |
| --- | --- |
| `id`, `propertyId` | Link target: the resource in the Property route of its module. A `debt` row targets its Invoice |
| `code`, `title` | The stable code, or the Tenant's name |
| `propertyCode`, `roomCode` | Context; `roomCode` is set for Room, Contract, Invoice and Debt |
| `state` | Room, Contract or Invoice status; for Debt `unpaid` or `partially_paid`; for a Tenant `active` or `inactive` |
| `matchedOn` | `code`, `name`, `phone`, `documentNumber` or `recipient`: the field that matched, never its value |
| `phone`, `isOverdue`, `outstanding`, `dueDate` | Tenant phone, and Debt figures; null for other kinds |

### Masking

A Tenant row carries the name, the status and the phone, and no other personal field: not the
document number, date of birth, address or email, even when the document number is what matched.
The phone is whole for a reader with `tenant.sensitive.read` at the Property, and for the current
primary holder of an active or pending-signature Contract at a Property the caller reads. Every
other phone is masked: all digits but the last three are replaced by `*`.

## Cost

A search sends at most two queries per searched kind (a count, then one page when the count is not
zero) and one lookup of Property codes for Tenant rows, inside one read snapshot.
