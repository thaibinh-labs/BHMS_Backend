# Contract API

Contracts, their participants, deposit, files and lifecycle. Request and response fields are in the
API reference at `/scalar`. This page holds the rules. Errors follow the
[error contract](../api-error-contract.md) and lists follow [pagination](../pagination.md).

```mermaid
stateDiagram-v2
    [*] --> draft : create
    draft --> pending_signature : submit
    pending_signature --> draft : revise
    pending_signature --> active : activate
    draft --> cancelled : cancel
    pending_signature --> cancelled : cancel
    active --> ended : close
```

## Basics

- A Contract rents one Room. A draft does not reserve it; only activation changes the Room.
- The rent is copied from the Room price at creation (or taken from `rentAmount`) and does not
  follow later price changes.
- The system numbers each Contract per Property, such as `HD-TRO01-0007`. Numbers are never reused.
- Responses are `no-store`. A Contract of another Property returns the same 404 as a missing one.

## Permissions

| Action | Needs |
| --- | --- |
| Create, edit, lifecycle, add or remove files | `contract.manage` |
| Record or void a deposit | `deposit.record` |
| Search, detail, deposit list, download files | `contract.read` |

A Cashier has `contract.read` but not `contract.manage`. Their detail omits `members` and
`occupants`, search returns no holder name, and searching by holder name returns 403.

## Routes

Base: `/api/v1/properties/{propertyId}/contracts`

| Route | Purpose |
| --- | --- |
| `POST /` | Create a draft (`Idempotency-Key` required) |
| `POST /search` | List and filter. Criteria are in the body to keep names out of logs |
| `GET /{contractId}` | Detail, including what blocks activation and which meters need readings |
| `PUT /{contractId}` | Replace the draft's terms |
| `PUT /{contractId}/participants` | Replace members and planned occupants |
| `POST /{contractId}/submit`, `/revise` | Move between `draft` and `pending_signature` |
| `POST /{contractId}/activate`, `/move-in` | Sign and activate, or confirm a later move-in |
| `POST /{contractId}/cancel`, `/close` | Cancel before activation, or end an active Contract |
| `POST /{contractId}/deposits`, `/deposits/{depositId}/void` | Record or void the deposit |
| `POST`, `GET`, `DELETE` under `/{contractId}/attachments` | Contract files |
| `POST /api/v1/properties/{propertyId}/deposits/search` | Deposits of a Property |

Every change sends the current `version`. A stale one returns `409 concurrency_conflict`. An action
in the wrong status returns `409 lifecycle_conflict`. A save that changes nothing writes no audit.

## Drafting

- The primary holder must be an active Tenant linked to the Property, with a phone or email. The
  Room must belong to the Property and not be `inactive`.
- There is exactly one primary holder and any number of co-tenants. A member does not have to live
  in the Room, and an occupant does not have to be a member.
- Occupants cannot exceed the Room capacity, and cannot start before the Contract.
- A Tenant whose stay overlaps another one is refused with `409 lifecycle_conflict`.
- A missing, inactive or unlinked Tenant gives the same validation message, so nothing is revealed.
- Submit needs `billingDay`, `chargeStartBasis` and `agreedDepositAmount` (zero is allowed).

## Deposit

- The deposit is money held for the Contract. It is not a Payment, not revenue and never offsets a
  Debt.
- The amount must equal the agreed deposit exactly. A bank transfer needs a reference.
- Only one deposit that is not voided can exist.
- While it stands, the Room, rent, agreed deposit and participants are locked (`termsLocked`).
- A deposit can be voided with a reason before activation. The record is kept.

## Activation and move-in

Activation changes the Contract, deposit, Occupancies and Room in one transaction, or nothing.
`signedOn` is not in the future and not before the start date. With `moveInDate` the Room becomes
`occupied`; without it, `pending_move_in` until `move-in` is called.

| Blocker | Meaning | Status |
| --- | --- | --- |
| `room_not_available` | The Room is taken or inactive | 409 |
| `deposit_required` | The agreed deposit has not been recorded | 409 |
| `no_occupants` | No occupant is planned | 400 |
| `participant_not_eligible` | A participant is no longer eligible | 400 |
| `capacity_exceeded` | Too many occupants | 400 |
| `stay_overlap` | A Tenant has an overlapping stay | 409 |

Only one Contract per Room can be active. If two are activated at once, one gets a 409 and is left
unchanged. Everyone moves in together. After activation the terms, participants and deposit are
locked.

## Cancel and close

- **Cancel** applies to `draft` and `pending_signature`, needs a reason, and is refused while a
  deposit stands. Planned stays are cancelled.
- **Close** applies to `active` and needs a reason and `actualEndDate`, which is not in the future
  and not before the move-in. Stays end on that date and the Room becomes `available` or
  `inactive`. The deposit stays `held` and no money is moved. A final bill is a
  [settlement invoice](../billing/invoice-contract.md).

## Meter readings at handover

When the Room has meters, a move-in records one reading per active meter, and closing a Contract
that was moved into records one as well. They are saved in the same transaction. A missing or extra
meter, or a value below the latest reading, is refused with `400 validation_failed`; a date in a
finalized period with `409 lifecycle_conflict`.

## Files

Up to 5 files of 10 MB each: images or PDF, checked from the file content. Files are private,
downloaded as attachments, and can change only while the Contract is not `ended` or `cancelled`.
Uploads are limited to 20 a minute per user. There is no virus scanning.

## Audit

Every successful change writes one `contract.*` audit event. It records which fields changed, never
amounts or personal data. Cancel, close and void keep their reason.
