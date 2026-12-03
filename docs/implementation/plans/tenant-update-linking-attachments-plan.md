# Tenant update, linking and attachments plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | MG-02 (`01-domain/tenant-occupancy-specification.md`), DEC-075–078, DEC-083, DEC-084; [Stage 3 plan](stage-3-implementation-plan.md) |
| Last reviewed | 2026-12-03 (status refreshed against the code on `main`; no code or tests run) |

Covers backend and frontend. The business rules live in the specification repository. This file says
how to build them, in three pull requests that each ship on their own. Deactivate/reactivate,
the primary-contact guard and every Contract/Occupancy part stay out (DEC-083).

## 1. Working rules

These rules apply to every commit below. They are the direction the first attempt missed.

| Rule | What it means here |
| --- | --- |
| Follow Rooms | `src/Application/Properties/Rooms` and `src/Web/Endpoints/Rooms.cs` are the template: one folder per operation holding `Command`, `CommandHandler` and `CommandValidator`, each in its own file |
| One type per file | A query and its validator never share a file |
| Full-replace update | `PUT` carries every editable field and `Version`, like `UpdateRoomCommand`. No JSON-merge patch |
| No helper layer up front | Do not add `TenantMutationAccess`, `TenantProjection`, `TenantSearchCriteria` or a second read-access class. Keep the logic in the handler. Extract a helper only when a third handler repeats the same code, and review the extraction as its own commit. `TenantReadAccess` already exists and stays |
| Small commits | One coherent change per commit, each passing tier 2 (build with 0 warnings, `csharpier check`, the test projects for the layers touched) |
| Spec first | If code and spec disagree, stop and fix the spec in `BHMS_Specifications` instead of choosing silently |

Branches: `feat/tenant-update`, `feat/tenant-owner-linking`, `feat/tenant-attachments`, in both
repositories. The backend merges before the frontend starts. This branch (`feat/tenant-update-linking-attachments`)
holds the plan only.

## 2. Pull request 1: update the profile

### Rules (DEC-076, DEC-083, DEC-084)

- Editable: full name, phone, email, gender, date of birth, address, occupation, workplace or school, note, EmergencyContact, identity document. Not status, Contract, Occupancy or Tenant reference.
- `tenant.manage` at the Property, plus `tenant.sensitive.read` for the sensitive fields (document, date of birth, address, EmergencyContact). A sensitive value sent without that capability returns 403. A sensitive field the caller cannot read stays unchanged on the server.
- Every update needs a meaningful reason. A stale `Version` returns 409 `concurrency_conflict`.
- `null` clears an optional field. Clearing EmergencyContact removes the group. Replacing or clearing the document frees the old number at once.
- The same validation as create: lengths, dates in `Asia/Ho_Chi_Minh`, document type and number together.
- Staff reach a Tenant only through an active link at the route Property (`TenantReadAccess`).

### Backend commits

| # | Commit | Content | Tests |
| --- | --- | --- | --- |
| 1 | `docs(tenants): specify update contract` | Add `PUT /api/v1/properties/{propertyId}/tenants/{tenantId}` to `docs/integration/tenants/tenant-contract.md`: body, errors, the no-change case, the unique-number race | `Test-Documentation.ps1` in CI |
| 2 | `feat(tenants): add profile update to the Tenant entity` | `Tenant.UpdateProfile` and `IdentityDocument` replacement reusing the create validation. Version stays the concurrency token | Domain.UnitTests: change, clear, invalid values |
| 3 | `feat(tenants): add the update audit definition` | `TenantAuditDefinitions.Update` and `AuditAction.UpdateTenant`. Changed-field markers only, plus the previous document number visible to `tenant.sensitive.read` (see section 5, item 1) | Application.UnitTests for the definition |
| 4 | `feat(tenants): add UpdateTenant command and handler` | `Commands/UpdateTenant/` with the three files. Load the Tenant tracked, with the active-link check, inside `MutationExecutor`. Check capabilities, version, then update and stage the audit. Map the unique-index violation with `TranslateConstraint` as create does. If nothing changed: return success, keep `Version`, write no audit | Application.UnitTests, Application.FunctionalTests (including the number-release case) |
| 5 | `feat(tenants): expose the update endpoint` | `Tenants.cs` gets `MapPut`, `UpdateTenantRequest`, the mapping and the endpoint description. No rate limit on update | Web.FunctionalTests |
| 6 | `docs(tenants): record the update contract as built` | Align the contract text with what shipped | |

### Frontend commits

| # | Commit | Content |
| --- | --- | --- |
| 1 | `feat(tenants): add the update API call and schema` | Port method, Zod schema and adapter next to the existing Tenant API. Strict schema, same as create |
| 2 | `feat(tenants): add the edit form` | Reuse the create form fields. Sensitive fields show only for users with `tenant.sensitive.read`. A required reason field |
| 3 | `feat(tenants): skip the request when nothing changed` | Compare the form with the loaded values; if equal, show "Không có thay đổi" and send nothing |
| 4 | `feat(tenants): handle update errors` | 409 stale version (reload prompt), 409 duplicate document, 403, 429 |
| 5 | `test(tenants): cover the edit flow` | Component tests with MSW, plus one live spec in `e2e/live` |

Done when: backend CI is green, the edit flow runs against the real backend, and a replaced
document number can be reused by another Tenant (AC-MG02-002/011).

## 3. Pull request 2: Owner-mediated linking

### Rules (DEC-075, DEC-078, DEC-083, DEC-084)

- Only the Owner links an existing Tenant to a Property, and only the Owner searches the whole scope (by name, phone or document number), with the same rate limit as the document-number search.
- The Owner or staff with `tenant.manage` at the Property ends that Property's link. The last link cannot be ended. The reason is optional.
- A Tenant is shared when it has ever been linked to more than one Property. Derive this from the links, ended ones included. No stored flag.
- A shared Tenant can be updated by the Owner only. This adds a guard to the update handler from PR 1.
- Ending a link grants no extra read access, and staff lose read access when the link ends.
- Each link or unlink raises the Tenant `Version`, and the caller sends `Version`.

### Backend commits

| # | Commit | Content |
| --- | --- | --- |
| 1 | `docs(tenants): specify search, link and unlink contract` | Routes, errors, rate limit, how the Owner is identified |
| 2 | `feat(tenants): add link and unlink behavior to the Tenant entity` | `LinkToProperty`, `EndLink`, `IsShared` over `TenantPropertyLink`. Rules: no duplicate active link at one Property, no ending the last link. Domain tests |
| 3 | `feat(tenants): add the Owner-only Tenant search` | `Queries/SearchTenantsInScope/` (query, handler, validator, one file each). Reuse the existing summary DTO and the document-number rate limit |
| 4 | `feat(tenants): add LinkTenant command` | `Commands/LinkTenant/`, Owner only, `Version` check, audit with `AuditPropertyId` set |
| 5 | `feat(tenants): add EndTenantLink command` | `Commands/EndTenantLink/`, Owner or `tenant.manage`, last-link guard, optional reason |
| 6 | `feat(tenants): require the Owner to update shared Tenants` | Add the guard to `UpdateTenantCommandHandler`. Functional test: staff updating a shared Tenant gets 403 |
| 7 | `feat(tenants): expose the link endpoints` | `Tenants.cs`, requests, descriptions |
| 8 | `docs(tenants): record the linking contract as built` | |

### Frontend commits

| # | Commit | Content |
| --- | --- | --- |
| 1 | `feat(tenants): add the scope search and link API calls` | Ports, schemas, adapters |
| 2 | `feat(tenants): add the Owner link dialog` | Owner-only entry point, search, confirm. Hidden for staff |
| 3 | `feat(tenants): add unlink with the last-link guard` | Explain why the last link cannot be removed |
| 4 | `feat(tenants): explain shared profiles` | Show a notice when staff cannot edit a shared Tenant. Needs a signal from the backend; see section 5, item 2 |
| 5 | `test(tenants): cover link and unlink` | MSW tests and a live spec |

## 4. Pull request 3: identity-document attachments

### Rules (DEC-083, DEC-084)

- At most 2 files per Tenant (front and back), each an image or PDF, each at most 5 MB. A file can be added only when the Tenant has an identity document.
- Private storage. Download only through the API after the permission check. Never a public URL.
- Write needs `tenant.manage` and `tenant.sensitive.read`. Read needs `tenant.sensitive.read`. A shared Tenant is written by the Owner only.
- Replacing or removing a file deletes the old one. Clearing or replacing the document deletes its files. The audit records the event, never the content.
- Each add, replace or remove raises the Tenant `Version`.

### Backend commits

| # | Commit | Content |
| --- | --- | --- |
| 1 | `docs(tenants): specify attachment contract` | Routes, the accepted format list, size limit, errors |
| 2 | `feat(tenants): add the attachment entity and migration` | `TenantAttachment` (side, content type, size, blob key) and the migration. Domain tests for the 2-file rule |
| 3 | `feat(infrastructure): add private blob storage for Tenant files` | `IFileStore` in Application, a Blob implementation in Infrastructure, Azurite in AppHost. Integration test against the emulator |
| 4 | `feat(tenants): add the content check` | Magic-byte detection, not the client `Content-Type`. Unit tests per format |
| 5 | `feat(tenants): add UploadTenantAttachment command` | Add or replace one side. Store first, commit the row, delete the old blob after commit |
| 6 | `feat(tenants): add DeleteTenantAttachment command` | |
| 7 | `feat(tenants): add GetTenantAttachment query` | Streams the file after the check. `NoStoreFilter` applies |
| 8 | `feat(tenants): delete files when the document changes` | Hook into the update handler from PR 1 |
| 9 | `feat(tenants): expose the attachment endpoints` | Multipart upload, download, delete |
| 10 | `docs(tenants): record the attachment contract as built` | |

Accepted formats proposed for the contract: JPEG, PNG, WebP, HEIC/HEIF, GIF, BMP, TIFF and PDF.
No virus scanning; the contract says so.

### Frontend commits

| # | Commit | Content |
| --- | --- | --- |
| 1 | `feat(tenants): add the attachment API calls` | Upload, download, delete |
| 2 | `feat(tenants): add the attachment panel` | Two slots, size and format check before upload, progress and errors |
| 3 | `feat(tenants): preview and download files` | Image preview and PDF download. HEIC and TIFF handling is an open question, section 5, item 3 |
| 4 | `test(tenants): cover attachments` | MSW tests and a live spec |

## 5. Open items to settle

| # | Item | Needed before |
| --- | --- | --- |
| 1 | The current `TenantAuditDefinitions` states that Tenant audit never holds a value, but DEC-083 keeps the old document number in audit. Decide the exact rule: previous number only, visible to `tenant.sensitive.read`, nothing else | PR 1, commit 3 |
| 2 | How the frontend learns a Tenant is shared: add `shared` to the detail response, or let the 403 explain it | PR 2, frontend commit 4 |
| 3 | HEIC and TIFF cannot be previewed in a browser. Choose: download only, convert on upload, or drop them. Ask before the frontend starts | PR 3, frontend commit 3 |
| 4 | How the Owner is identified in a handler, and the route for the scope-wide search | PR 2, commit 1 |
| 5 | The reason for update: where it is stored in the audit event, following how Room status changes store theirs | PR 1, commit 3 |

## 6. Verification

- Each commit: tier 2 from `CLAUDE.md`, chained with `&&`.
- Each pull request: the full suite once, in the background, and the frontend checks (`check-types`, `lint`, related tests, `check-boundaries`).
- Evidence: one live run against the real backend per pull request, recorded in the PR body.

## Status and evidence

- 2026-12-03: update, linking and attachments are on `main` in the backend and the frontend
  (`UpdateTenant`, `LinkTenant`, `EndTenantLink`, `SetTenantAttachment` and the matching Tenant
  screens). The contract accepts HEIC and TIFF files (`docs/integration/tenants`).
