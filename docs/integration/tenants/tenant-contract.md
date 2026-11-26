# Tenant API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-02 specification](../../../../BHMS_Specifications/01-domain/tenant-occupancy-specification.md); DEC-075–079, DEC-082–084, DEC-086 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md) |
| Last reviewed | 2026-11-22 (deactivate, reactivate, the contact guard and the Contract views added for Stage 4) |

Covers create, search, detail, update, Owner-mediated linking and identity-document attachments of
a Tenant, plus deactivate, reactivate and the Contract roles and stays of a Tenant. Errors follow the
[Problem Details contract](../api-error-contract.md); paging follows [pagination](../pagination.md).

## Concepts

- **Tenant:** one identity per person in the management scope, independent of Room and Contract.
  Status is `active` or `inactive`; every Tenant created in 3.1 is `active`.
- **Preparation link:** created together with the Tenant at the route Property. It means "prepared
  at this Property", not "lives here". The Owner adds a link to another Property, and the Owner
  or `tenant.manage` at a Property ends that Property's link. An ended link stays as history.
- **Shared Tenant:** one that has ever been linked to more than one Property, ended links included.
  The flag is derived from the links and never stored. Ending a link does not clear it. Only the
  Owner may update a shared Tenant.
- **Readable Tenant:** a Tenant with an active preparation link at the route Property. A Tenant
  linked only to other Properties is hidden (404), even for staff who manage those Properties.
  Owner reads under the same route context.

## Capabilities and field classes

All routes use contextual capabilities at the route Property ([DEC-074](../access/property-authorization.md)).

| Field class | Fields | Read needs | Write needs |
| --- | --- | --- | --- |
| Basic | id, fullName, phone, email, gender, occupation, workplaceOrSchool, note, emergencyContact, status | `tenant.read` | `tenant.manage` |
| Sensitive | dateOfBirth, permanentAddress, identityDocument | `tenant.read` + `tenant.sensitive.read` | `tenant.manage` + `tenant.sensitive.read` |

- A response omits every field the caller can't read. The key is absent, not null and not masked.
  Clients must treat an absent key as "not visible", and a null value as "not provided".
- A create request that sets any sensitive field to a non-null value without
  `tenant.sensitive.read` is rejected with `403 forbidden`. Nothing is dropped silently.

## Field rules

Lengths are Unicode code points after trimming. Optional strings that are empty or whitespace
become null. Unknown JSON members are rejected with `400 validation_failed`.

| Field | Rule |
| --- | --- |
| fullName | Required, 1–200 |
| phone | Optional, ≤ 50; digits, spaces, `-`, `.`, `(`, `)`, and `+` only as the first character; at least 3 digits. Not unique |
| email | Optional, ≤ 254; one `@` with non-empty local and domain parts, no whitespace. Not unique |
| gender | Optional; exactly `male`, `female`, `other`, `unspecified` (case-sensitive) |
| dateOfBirth | Optional `YYYY-MM-DD`; not after today in Asia/Ho_Chi_Minh |
| permanentAddress | Optional, ≤ 1000; newlines allowed |
| occupation | Optional, ≤ 200 |
| workplaceOrSchool | Optional, ≤ 300 |
| note | Optional, ≤ 2000; newlines allowed |
| emergencyContact | Optional object: name required ≤ 200, relationship optional ≤ 100, phone (as above) or email (as above), at least one of the two |
| identityDocument | Optional object: type required, exactly `CCCD`, `passport`, `other`; number required ≤ 100; issueDate optional `YYYY-MM-DD`, not after today in Asia/Ho_Chi_Minh and not before dateOfBirth; issuePlace optional ≤ 300 |

- Control characters are rejected in every string. Newline (`\n`, and `\r\n`) is allowed only in
  permanentAddress and note.
- Unicode and Vietnamese accents are kept exactly as entered.
- **Normalized document number:** trimmed and upper-cased (invariant). Leading zeros and punctuation
  are kept. It is unique across the whole management scope, inactive Tenants included. Type is not
  part of the key.
- **Normalized phone:** a leading `+` kept, every other non-digit removed. Used only for search.
- **Normalized name:** Vietnamese accents removed (`đ`/`Đ` → `D`), upper-cased, whitespace runs
  collapsed. Used only for search; responses always show fullName as entered.
- Field error keys use Application names: `FullName`, `EmergencyContact.Phone`,
  `IdentityDocument.Number`, and so on.
- Required members, as on other routes: `fullName` always; `emergencyContact.name` when
  `emergencyContact` is sent; `identityDocument.type` and `identityDocument.number` when
  `identityDocument` is sent. A missing member fails binding with `400 validation_failed` and no
  field key. A member that is present but empty or whitespace returns its field key.

## Create

`POST /api/v1/properties/{propertyId}/tenants` requires `tenant.manage`, plus
`tenant.sensitive.read` when a sensitive field is set.

```json
{
  "fullName": "Nguyễn Văn An",
  "phone": "0901 234 567",
  "email": null,
  "gender": "male",
  "dateOfBirth": "1999-04-01",
  "permanentAddress": null,
  "occupation": null,
  "workplaceOrSchool": null,
  "note": null,
  "emergencyContact": { "name": "Nguyễn Thị Bình", "relationship": "Mẹ", "phone": "0902 000 111", "email": null },
  "identityDocument": { "type": "CCCD", "number": "079099000123", "issueDate": "2021-06-10", "issuePlace": null }
}
```

Nullable members may be omitted, which means null.

**Success:** `201 Created`, `Location: /api/v1/properties/{propertyId}/tenants/{id}` and a minimal body
with no personal data, so the idempotency receipt holds none (DEC-079):

```json
{ "id": "6f0c…", "propertyId": "1a2b…", "version": 123 }
```

The client loads the detail route to show the profile.

**Idempotency:** the `Idempotency-Key` header is **required** on this route (REQ-TENANT-011). A
missing key returns `400 validation_failed` on `Idempotency-Key`. Otherwise the
[shared create idempotency rules](../api-error-contract.md#create-idempotency) apply unchanged: same
key and body within 30 days returns the original 201 after re-checking current access; after
expiry, `409 lifecycle_conflict` and the Tenant is never created again; same key with a different
body, `409 concurrency_conflict`.

**Duplicate document number:** `409 duplicate_resource`. It is the only duplicate key on this route,
so the code identifies it; like every other duplicate response the body has a message and no
`errors` map. The body is identical whether or not the caller can see the existing Tenant: no id,
name or Property. A caller
with `tenant.sensitive.read` can then search by document number; it finds the existing Tenant only
when it is readable at this Property.

**Transaction and audit:** the Tenant, its preparation link, the idempotency completion and one
`tenant.create` success audit commit atomically; any failure rolls back all of them. The audit holds
the Tenant id and Property id and whether an identity document was given. It holds no name, phone,
document number or other field value. Duplicate rejection writes one minimized denial with internal
reason `tenant.duplicate_document`. Global Tenant audit is Owner-only; Property-scoped audit follows
MG-06.

## Update

`PUT /api/v1/properties/{propertyId}/tenants/{tenantId}` requires `tenant.manage`, plus
`tenant.sensitive.read` when a sensitive field is set. It replaces every editable
member, like Room update. The body is the create body plus `version` and `reason`:

```json
{
  "fullName": "Nguyễn Văn An",
  "phone": "0901 234 567",
  "email": null,
  "gender": "male",
  "dateOfBirth": "1999-04-01",
  "permanentAddress": null,
  "occupation": null,
  "workplaceOrSchool": null,
  "note": null,
  "emergencyContact": null,
  "identityDocument": { "type": "CCCD", "number": "079099000124", "issueDate": "2021-06-10", "issuePlace": null },
  "version": 123,
  "reason": "Sửa số CCCD nhập sai"
}
```

- Every profile member must be present. A nullable member sent as `null` is cleared;
  `emergencyContact: null` removes the whole group and `identityDocument: null` removes the document.
  A missing member fails binding with `400 validation_failed`. Status, Contract, Occupancy and the
  Tenant reference are not editable here.
- `reason` is required for every update: a meaningful text of at most 500 code points, as for other
  status changes. `version` is the value from the last read.
- Field rules, normalization and the document-number rule are the same as for create.
- **Sensitive fields:** dateOfBirth, permanentAddress and identityDocument, as on create (emergencyContact is a basic field). A caller without `tenant.sensitive.read` never sees the sensitive fields, so
  such a caller sends them as `null`, and the server keeps the stored values. A non-null sensitive
  value from that caller returns `403 forbidden` and nothing changes, as on create. A caller with
  `tenant.sensitive.read` replaces them, and `null` clears them.
- **Document number:** replacing or clearing the document frees the old number at once, in the same
  transaction. Another Tenant may use it afterwards. If the new number belongs to another Tenant the
  response is `409 duplicate_resource`, identical to create.
- **No change:** when the body equals the stored profile, the response is `200` with the unchanged
  `version`. Nothing is written and no audit is created. The reason is not checked against history.
  The frontend does not send this request.
- **Success:** `200` with a minimal body, `{ "id", "propertyId", "version" }`, and no personal data. The client loads the detail route to show the profile.
- **Concurrency:** a stale `version` returns `409 concurrency_conflict`; nothing changes.
- **Transaction and audit:** the update and one `tenant.update` success audit commit atomically. The
  audit holds the Tenant id, the Property id, the business reason, the names of the changed fields and,
  when the document was replaced or cleared, the previous document number. No other value is stored.
  The previous number is visible to the Owner or a caller with `tenant.sensitive.read`.
- **Access:** staff reach the Tenant only through an active preparation link at the route Property.
  A Tenant that is missing or not readable there returns `404 resource_not_found`, with the same body.
  Authorization runs before validation, as on the other routes.
- No rate limit applies to update.

## Search

`POST /api/v1/properties/{propertyId}/tenants/search` requires `tenant.read`. It is a POST so personal
criteria stay out of URLs, proxy logs and access logs. The body is never logged or sent to telemetry.

```json
{ "fullName": "an", "phone": null, "documentNumber": null, "page": 1, "pageSize": 20 }
```

| Criterion | Match |
| --- | --- |
| fullName | Optional, ≤ 200. Contains match on the normalized name, so `an` matches `Nguyễn Văn An` and `AN` |
| phone | Optional, ≤ 50. Contains match on the normalized phone, at least 3 digits |
| documentNumber | Optional, ≤ 100. Exact match on the normalized number. Needs `tenant.sensitive.read`, otherwise `403 forbidden` |

- Criteria combine with AND. No criteria lists every readable Tenant.
- Scope (readable at the route Property) is applied before filters, `totalCount` and paging.
- Order: normalized name, then id.
- Paging: `page`/`pageSize` in the body, defaults 1/20, size 1–100, same validation as the shared convention.

**Response:** `200` with `PageResponse<TenantSummaryResponse>`. Each item has `id`, `fullName`, `phone`,
`status`, and `version`, following the field-class rules (all basic). No Contract, Room or Occupancy
data.

**Possible duplicate phone warning:** the client runs this search with the entered phone before
create and shows matches as a warning. Only readable Tenants can appear; hidden Tenants are never
counted or hinted. A matching phone never blocks create.

## Link and unlink

Only the Owner links an existing Tenant to a Property. The Owner finds the Tenant with the scope
search, then links it. Both routes send the Tenant `version` and move it, because a link belongs to
the same consistency boundary as the profile (DEC-076).

**Scope search:** `POST /api/v1/tenants/search`, Owner only, `403 forbidden` for anyone else. The
body and result are those of the Property search (`fullName`, `phone`, `documentNumber`, paging) and
the search runs over the whole management scope instead of one Property. At least one criterion is
required, otherwise `400 validation_failed`, so the route can't list every Tenant. The optional
`notLinkedToPropertyId` narrows the search to the Tenants with no active link at that Property, so
the Owner can list the people to link; with it, every criterion is optional. A Tenant whose link
there ended is listed again. The search is not rate limited. Items carry `id`, `fullName`, `phone`,
`status` and `version`, nothing from Contract, Room or other Properties.

**Link:** `POST /api/v1/properties/{propertyId}/tenants/{tenantId}/link`, body `{ "version": 123 }`.
Owner only. The Tenant is found anywhere in the scope; a missing one returns `404`. Success is
`200` with `{ "id", "propertyId", "version" }` and starts an active link at the route Property. A
stale `version` returns `409 concurrency_conflict`. A Tenant already actively linked there returns
`409 lifecycle_conflict`. A Tenant whose earlier link at the same Property ended may be linked again;
the old link stays as history. One `tenant.link` audit holds the Tenant id and the route Property id.

**Unlink:** `POST /api/v1/properties/{propertyId}/tenants/{tenantId}/end-link`, body
`{ "version": 123, "reason": "optional" }`. The Owner, or a caller with `tenant.manage` at the route
Property. The Tenant must be actively linked there, otherwise `404 resource_not_found`. The last
active link of a Tenant can't be ended: `409 lifecycle_conflict`. A Tenant that is a member or an
Occupant of a `draft`, `pending_signature` or `active` Contract at the route Property keeps its
link the same way, until it is removed from that Contract or the Contract is `ended` or
`cancelled` (DEC-086). Success is `200` with
`{ "id", "propertyId", "version" }`. A caller without access to a Tenant elsewhere learns nothing
about it. The reason is optional, at most 500 code points, and goes to the `tenant.end_link` audit.
The ended link grants no read access (see Readable Tenant) and does not clear the shared flag.

**Updating a shared Tenant:** a non-Owner gets `403 forbidden` from the update route, even when the
caller has `tenant.manage` and `tenant.sensitive.read` at every Property involved. The Owner is not
exempt from any other rule.

## Deactivate and reactivate

`POST /api/v1/properties/{propertyId}/tenants/{tenantId}/deactivate` and `.../reactivate`, body
`{ "reason": "...", "version": 12 }`. They need `tenant.manage` at the route Property, the current
`version` and a reason (required, one line, at most 500 characters), and only the Owner on a shared
Tenant. Success is `200` with `{ "id", "propertyId", "version" }`. A stale `version` is `409
concurrency_conflict`. The caller reaches only a Tenant with an active link at the route Property,
otherwise `404 resource_not_found`.

- **Deactivate** is refused with `409 lifecycle_conflict` while the Tenant is a member of an `active`
  Contract or has a current (`active`) stay, in any Property (BR-TENANT-009). A member of a `draft`
  or `pending_signature` Contract is **not** blocked, but that Contract can no longer be
  activated: its activation reports `participant_not_eligible` (DEC-086). The profile, the links and
  the history stay.
- **Reactivate** lets the Tenant be chosen for new work again.
- A repeat (deactivating an inactive Tenant, reactivating an active one) returns `200`, keeps the
  `version` and writes no audit event.
- Each change writes one `tenant.deactivate` or `tenant.reactivate` audit event with the reason.
  `status` on the detail is `active` or `inactive`.

## Primary contact guard

An update (`PUT`) that would leave **both** `phone` and `email` empty is refused with `400
validation_failed` on `Phone` while the Tenant is the primary holder of a `draft`,
`pending_signature` or `active` Contract, in any Property (BR-OCC-004, DEC-086). Keeping one of the
two is fine. Once the Contract is `ended` or `cancelled`, or the Tenant is only a co-tenant or an
Occupant, both may be cleared.

## Contract roles and stays

Two reads, separate from the profile so that one failing does not hide the other (REQ-TENANT-007).
Both need `tenant.read` and `contract.read` at the route Property, show only Contracts of that
Property, and return `404 resource_not_found` for a Tenant not readable there. A Cashier holds both
capabilities.

- `GET .../tenants/{tenantId}/contract-roles` returns an array, newest start first, of
  `contractId`, `contractCode`, `contractStatus`, `role` (`primary_contract_holder` or
  `co_tenant`), `isPrimary`, `roomId`, `roomCode`, `startDate`, `plannedEndDate` and
  `actualEndDate`. A Tenant who only lives in a Room has no role here.
- `GET .../tenants/{tenantId}/occupancies` returns an array, newest start first, of `id`,
  `contractId`, `contractCode`, `roomId`, `roomCode`, `status` (`planned`, `active`, `ended`,
  `cancelled`), `startDate` and `endDate`. `endDate` is the first day the Tenant is no longer there,
  and is null while the stay is open. The history is kept after the Tenant, the Contract or the Room
  becomes inactive or ended (BR-OCC-017).

After a Contract is `ended` or `cancelled` the Tenant's link at the Property can be ended (see
[Link and unlink](#link-and-unlink)); the Contract keeps showing the participant's name, and the
profile is no longer readable there.

## Attachments

A Tenant with an identity document may have up to two files for it: the `front` and the `back`.
Files live in private blob storage. They are never public: every byte goes through these routes
after the permission check.

| Rule | Value |
| --- | --- |
| Sides | `front`, `back`. One file per side, so at most 2 per Tenant |
| Size | At most 5 MB (5 242 880 bytes) per file, and not empty. The request itself is capped at 6 MB, so a file between the two is `400` and a larger request is `413` before the file is read |
| Formats | JPEG, PNG, WebP, GIF, BMP, TIFF, HEIC/HEIF and PDF |
| Content check | The server reads the first bytes (magic numbers) and ignores the client `Content-Type` and file name. The detected type is stored and returned. A file that is none of the formats above is `400 validation_failed` on `File` |
| Precondition | The Tenant has an identity document, otherwise `409 lifecycle_conflict` |

**Permissions:** write (add, replace, remove) needs `tenant.manage` and `tenant.sensitive.read` at the
route Property, and only the Owner may write on a shared Tenant (`403 forbidden`). Read (download and
the `attachments` member of the detail) needs `tenant.sensitive.read`. The Tenant must be readable at
the route Property, otherwise `404 resource_not_found`. Every attachment route needs `tenant.read`.

**Add or replace:** `PUT /api/v1/properties/{propertyId}/tenants/{tenantId}/attachments/{side}` with
`?version=` (the Tenant version) and the file as the raw request body. Any `Content-Type` is
accepted and ignored. Replacing a side deletes the old file. Success is `200` with `{ "id", "propertyId", "version" }`. A stale version returns
`409 concurrency_conflict`.

**Remove:** `DELETE /api/v1/properties/{propertyId}/tenants/{tenantId}/attachments/{side}?version=123`.
The file is deleted. A side with no file returns `404 resource_not_found`. Success is `200` with the
minimal body above.

**Download:** `GET /api/v1/properties/{propertyId}/tenants/{tenantId}/attachments/{side}` returns the
bytes with the detected `Content-Type`, `Content-Disposition: attachment`,
`X-Content-Type-Options: nosniff` and `Cache-Control: no-store`. A side with no file returns `404`.

**Detail:** `attachments` is an array of `{ "side", "contentType", "size" }`, empty when there are none.
Like the other sensitive members, the key is absent without `tenant.sensitive.read`.

**Version and audit:** adding, replacing or removing a file moves the Tenant `version`, because the
files belong to the same consistency boundary as the profile. One `tenant.attachment_set` or
`tenant.attachment_remove` audit holds the Tenant id, the Property id and the side, and never the file
content, its name or its type. Removing the document, or changing its type or number (case and
surrounding spaces do not count), deletes both files in the same update. The `tenant.update` audit stays as described under Update.

**Storage and failures:** the database row and the file are two stores, so the order is chosen to leave
no row without a file. A new file is written first, the row is committed, and only then is the old file
deleted. A crash in between can leave an unreferenced file, never a row pointing at a missing file.
The same order applies when an update deletes the files. The deletion after the commit is logged
and never fails the request. shortcut: no cleanup job for such leftovers yet, add one before production traffic.

## Detail

`GET /api/v1/properties/{propertyId}/tenants/{tenantId}` requires `tenant.read`.

**Response:** `200` with `TenantResponse`: `id`, `propertyId` (the route context), `status`,
`version`, `createdAt`, and every profile field the caller can read, following the field-class
rules, `shared` (boolean) and `attachments` (see Attachments). `emergencyContact` and `identityDocument` are objects or null. There are no Contract roles,
Occupancy history, counts or empty placeholder collections; those sections don't exist yet.

## Status codes

| Case | Response |
| --- | --- |
| Property missing or hidden from the caller | 404 `resource_not_found` |
| Property visible, capability missing | 403 `forbidden` |
| Sensitive field written or document search without `tenant.sensitive.read` | 403 `forbidden` |
| Update, link or unlink with a stale `version` | 409 `concurrency_conflict` |
| Link or unlink by a caller who may not (scope search, link: not the Owner; update of a shared Tenant: not the Owner) | 403 `forbidden` |
| Link an already linked Tenant, or end its last active link | 409 `lifecycle_conflict` |
| Attach a file to a Tenant with no identity document | 409 `lifecycle_conflict` |
| Empty, oversized or unsupported file | 400 `validation_failed` on `File` |
| Attachment write on a shared Tenant by a non-Owner | 403 `forbidden` |
| Remove or download a side with no file | 404 `resource_not_found` |
| Tenant missing, or not readable at the route Property | 404 `resource_not_found` (same body for both) |
| Invalid field, unknown member, missing `Idempotency-Key` | 400 `validation_failed` |
| Duplicate document number (create or update) | 409 `duplicate_resource` |
| Idempotency conflicts | 409 `concurrency_conflict` or `lifecycle_conflict`, as above |
| Rate limit exceeded | 429 `http_error` with `Retry-After` seconds |

Authorization runs before field validation, so a caller without access never learns which fields
are invalid. Request binding runs first: malformed JSON, a wrong JSON type, an unknown or missing required
member, or a missing `Idempotency-Key` returns `400 validation_failed` before authorization, as on every other
route. Reads write no denial audit.

## Rate limits (interim anti-enumeration)

Per signed-in user, in a one-minute fixed window, in memory:

| Operation | Policy | Limit |
| --- | --- | --- |
| Create | `sensitive-create` | 20 per minute |
| Search, in the Property or the whole scope | `sensitive-search` | 120 per minute |
| Add or replace a file | `upload` | 20 per minute, shared with Contract files |

Creation is limited because a duplicate document number reveals that a hidden Tenant exists. A
rejected create is answered before the idempotency check, so its `Idempotency-Key` stays unused.
The search limit counts every search, whatever its criteria. Every route also has the global limit.
The limits hold only while the API runs as a single instance (DEC-082); the [rate limiting design](../../architecture/rate-limiting.md) gives the
path to a shared store.

## Frontend notes

- Generate a new `Idempotency-Key` (UUID) per create intent, and resend the same key and body when
  the outcome is unknown.
- Never put search criteria in the route, query string or query key.
- Hide sensitive inputs when the session lacks `tenant.sensitive.read` at the Property; the server
  still decides.
- On `409 duplicate_resource`, show the duplicate message; when the user has `tenant.sensitive.read`,
  offer to search by that document number.
- Show `CCCD` in upper case. Label `active`/`inactive`, Gender and DocumentType in Vietnamese; the
  English values stay stable in the API.
