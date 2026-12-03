# Stage 3 implementation plan: Tenant and Occupancy

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | MG-02 (`01-domain/tenant-occupancy-specification.md`), DEC-075–082, MG-06; [backend strategy](backend-implementation-strategy.md) |
| Last reviewed | 2026-12-03 (status refreshed against the code on `main`; no code or tests run) |

Covers backend and frontend. Only checkpoint 3.1 is authorized (DEC-082). Later checkpoints are
listed so their order and open decisions are visible. Each one needs its own DEC before work starts.

## 0. Before coding

| # | Item | Why |
| --- | --- | --- |
| 0.1 | Merge spec commit `0e92107` (branch `docs/spec-vietnamese-revision`) into spec `main` | DEC-082 is pushed but not merged. Spec `main` still ends at DEC-081, so 3.1 has no authorization on the source of truth |
| 0.2 | In the same spec PR, fix MG-02 §13.2 last sentence ("checkpoint 3.1 chưa được phép triển khai") and the §1 status line | They contradict DEC-082 |
| 0.3 | Bring local checkouts to `main` (frontend is on `chore/faster-tests`) | Start the branches from current `main` |

## 1. Checkpoint map

The spec names 3.1, 3.3/3.4, 3.6, 3.7 and 3.8 (DEC-077). The labels for 3.2 and 3.5 are proposed here.

| Checkpoint | Scope | Depends on | Open decision before authorization |
| --- | --- | --- | --- |
| **3.1** | Tenant create, search, detail in Property context | — | None. Authorized by DEC-082 |
| 3.2 (proposed) | Owner-mediated linking of an existing Tenant to another Property | 3.1 | Link lifecycle: who ends preparation and when (DEC-075) |
| 3.3 | Profile update | 3.1 | Document replacement and old-number reservation (DEC-076, AC-MG02-002); primary contact update guard |
| 3.4 | Deactivate and reactivate | 3.3 | Same guards. BR-TENANT-009 needs Contract state, so the guard is trivial until Stage 4 |
| 3.5 (proposed) | Attachments for IdentityDocument | 3.3 | Ownership, validation, access, lifecycle and storage (DEC-077) |
| 3.6 | Initial participants (PrimaryContractHolder, ContractMember, planned Occupant) | Stage 4 Contract draft | Incomplete draft, minimum occupants, withdraw and re-add plan |
| 3.7 | Move-in, Occupancy dates, capacity | 3.6, Contract activation | `[start, end)` vs inclusive range, timezone, same-day change, group move-in |
| 3.8 | Occupancy end on administrative closure, history | 3.7, Contract closure | Closing a never-moved-in Contract, history snapshot |

3.6–3.8 can't be accepted with a fake Contract (DEC-077), so build them inside Stage 4, not before it.
Stage 3 on its own ends at 3.5.

## 2. Checkpoint 3.1: Tenant create, search, detail

### Scope

In: REQ-TENANT-001/002/005/006/008/009/011, WF-TENANT-001 (create only), WF-TENANT-002,
AC-MG02-001/007/009/010/012/013/014.

Out: update, deactivate/reactivate, Owner-mediated linking, attachments, any Contract/Occupancy
section, global Tenant creation without a Property. The detail page shows no Contract roles or
Occupancy history, not even empty placeholders (§13.2).

### Rules to implement

| Area | Rule | Source |
| --- | --- | --- |
| Identity | One Tenant per person in the management scope; creation links it to the Property by an active preparation link | DEC-075 |
| Fields | Lengths, Gender and DocumentType sets, unknown fields and control characters rejected, whitespace-only optional strings become null, newlines only in free-text fields | DEC-078 |
| Document | At most one; type and number together; number trimmed and upper-cased invariant, unique across the whole scope including inactive | DEC-076 |
| Dates | DateOfBirth and IssueDate ≤ today in Asia/Ho_Chi_Minh; IssueDate ≥ DateOfBirth | DEC-078 |
| EmergencyContact | Name plus phone or email; relationship optional | BR-TENANT-006 |
| Write access | `tenant.manage` at the Property; any sensitive field also needs `tenant.sensitive.read` there, otherwise reject (never drop silently) | DEC-076 |
| Read access | Active preparation link (or other current relationship) plus current capabilities at that Property; ended links grant nothing | DEC-078 |
| Field visibility | Fields without permission are omitted, not masked | DEC-078 |
| Search | Name accent- and case-insensitive; phone normalized; document number needs `tenant.sensitive.read`; scope applied before filter, count and paging | DEC-082, DEC-076 |
| Privacy | Search criteria never in URL, logs or telemetry; duplicate rejection never reveals the other Tenant or Property | DEC-076 |
| Phone warning | Possible duplicate shown before create, only from Tenants the user can see | DEC-082 |
| Anti-enumeration | Per-user rate limit on create and on document-number search; single instance only | DEC-082 |
| Replay | Durable key record (never expires, never reused); minimal result kept exactly 30 × 24 h; then lifecycle conflict, never re-create; no raw personal data stored | DEC-079 |
| Audit | Create and audit commit atomically; global Tenant audit Owner-only | DEC-076, DEC-078 |

### Backend (`feat/tenant-create-search-detail`)

Follow the Rooms slice (`src/Application/Properties/Rooms`, `src/Web/Endpoints/Rooms.cs`).

1. **Contract first.** [Tenant contract](../../integration/tenants/tenant-contract.md) (DEC-081 requires
   it before code). Routes:
   - `POST /api/v1/properties/{propertyId}/tenants` with a required `Idempotency-Key`
   - `POST /api/v1/properties/{propertyId}/tenants/search` (body, so criteria stay out of URLs and access logs)
   - `GET /api/v1/properties/{propertyId}/tenants/{tenantId}`
   Change the contract doc first if implementation shows it is wrong, and tell the frontend.
2. **Domain** (`src/Domain/Tenants`): `Tenant` aggregate with `IdentityDocument` and
   `EmergencyContact` owned values, `TenantStatus` (`active`/`inactive`), `TenantPropertyLink`
   (preparation, start/end). Invariants: full name, document type+number pair, contact completeness,
   date order. Normalizers for document number, phone and search name (strip diacritics, `đ`→`d`,
   upper-case) next to `TextRules`.
3. **Persistence:** EF configuration, unique index on `NormalizedDocumentNumber` (nullable, filtered),
   index on normalized name and phone, xmin/`Version` concurrency, one migration `AddTenants`.
   Store the normalized name in a column; don't depend on the PostgreSQL `unaccent` extension.
4. **Application:** `CreateTenantCommand` (+ validator, handler via `MutationExecutor`, audit
   definitions without sensitive values), `SearchTenantsQuery` (paged, `PagedResult<T>`),
   `GetTenantQuery`. A `TenantReadAccess` helper resolves readable Tenants from active links and
   capabilities, used by both queries. Map DB unique violation on the document number to a generic
   conflict code.
5. **Idempotency:** reuse `WithIdempotency(Capabilities.TenantManage, propertyScoped: true)`, with the
   header required on this route. The create response is minimal (id, propertyId, version), so the
   stored receipt holds no personal data and the shared store needs no change.
6. **Rate limit:** a per-user (not per-IP) fixed-window policy beside `IdentityRateLimitPolicy`, on
   create and on searches that carry a document number. Mark it `shortcut: in-memory per instance,
   move to a shared store before running more than one replica`.
7. **Messages:** en/vi `.resx` entries for new errors.
8. **Tests:**
   - Domain.UnitTests: normalizers (Vietnamese accents, `đ`, leading zeros, punctuation), invariants, date boundary in Asia/Ho_Chi_Minh around UTC midnight.
   - Application.FunctionalTests: AC-MG02-001, 007, 009, 010 (concurrent replay), 012, 013, 014; scope before count; hidden duplicate gives no hint.
   - Infrastructure.IntegrationTests: migration and unique index.
   - Web.FunctionalTests: routes, auth, rate limit 429, no criteria in logs.
9. **Docs:** strategy row, traceability checklist `docs/implementation/traceability/stage-3-1-traceability.md`, dated evidence.

### Frontend (`feat/tenant-create-search-detail`)

Follow `docs/architecture/new-module.md` and `docs/architecture/forms.md`.

1. `features/tenants/{api,components,hooks,lib}`; routes in `lib/api-routes.ts`; keys in
   `features/tenants/api/tenant-keys.ts` (add `tenants` to `QueryDescriptor['module']`). Search
   criteria go in the request body; don't put them in the query key (the key holds a hash or
   nothing, and the URL keeps no personal criteria).
2. Zod schemas matching the contract; fields can be absent (omitted when not permitted).
3. Switch `tenant-occupancy` in `app/route-catalog.ts` to `available`. Tenant pages live under the
   current Property context.
4. Screens: search list (name, phone, document number when allowed) with loading, empty, no-result,
   forbidden and retry states; create form (RHF + Zod, full name only required, sensitive fields
   hidden without `tenant.sensitive.read`, phone duplicate warning before submit,
   `use-tenant-command` sending an `Idempotency-Key`); detail page with Profile only.
5. Errors by `ApiError` code: duplicate document, rate limit (show retry time), lifecycle conflict.
6. vi/en strings; labels for Gender and DocumentType (`CCCD` stays upper-case).
7. Tests: Vitest for schemas, form rules and hidden fields; MSW handlers; one Playwright `@smoke`
   for create → search → detail; one live spec in `e2e/live` against the real backend.

### Order and done

1. Spec PR (0.1, 0.2) merged.
2. Backend contract doc reviewed.
3. Backend slice, PR, CI green.
4. Frontend slice against the contract (MSW), then live run against the backend.
5. Done when AC-MG02-001/007/009/010/012/013/014 have test evidence, both PRs are merged, and the
   live create → search → detail run is recorded in evidence.

## 3. Risks

- **Anti-enumeration acceptance is still pending** (DEC-078/079). The per-user limit is the interim
  measure DEC-082 accepts; it fails once there are two instances.
- **Accent-insensitive search** depends on our normalizer; names with rare combining marks need tests.
- **Read access by active link only** means a Tenant becomes invisible to staff when the link ends
  in a later checkpoint. That is intended (DEC-078), but the UI must explain it.

## Status and evidence

- 2026-12-03: checkpoints 3.1 to 3.5 are on `main`: create, search and detail, profile update,
  Owner linking and unlinking, status change, and identity-document attachments (commands in
  `src/Application/Tenants/Commands`). Checkpoints 3.6 to 3.8 were built inside Stage 4, as this
  plan said they would be.
