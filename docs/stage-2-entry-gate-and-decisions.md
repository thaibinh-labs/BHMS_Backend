# Stage 2 Checkpoint 2.0 — entry gate and decisions

## 1. Status and boundary

Checkpoint 2.0 is complete as a documentation and verification checkpoint on 2026-09-05.
The verified implementation base was commit `5104e29` (`Stage 2: Implementation plan`), and the
worktree was clean before this checkpoint's documentation changes.

This checkpoint does not add a business entity, `DbSet`, migration, endpoint, or speculative
PropertyScope persistence. Those changes start with the `CreateProperty` vertical slice in
Checkpoint 2.1. The purpose of 2.0 is to prove the Stage 1 platform can safely accept that slice and
to remove decisions that could otherwise change its first migration or public contract.

## 2. Stage 1 platform entry evidence

The gate was run from `D:\Work\Personal_Projects\BHMS\BHMS_Backend` with .NET SDK `10.0.400` and
Docker Engine `29.6.2`. Aspire created the PostgreSQL resources used by the two database-backed
test projects.

| Gate | Command/evidence | Result |
|---|---|---|
| Solution build | `dotnet build BHMS_Backend.slnx --no-restore` | Pass: 0 warnings, 0 errors |
| Domain tests | `dotnet test tests/Domain.UnitTests --no-restore --no-build` | Pass: 3/3 |
| Application unit tests | `dotnet test tests/Application.UnitTests --no-restore --no-build` | Pass: 13/13 |
| Infrastructure unit tests | `dotnet test tests/Infrastructure.UnitTests --no-restore --no-build` | Pass: 12/12 |
| Web functional tests | `dotnet test tests/Web.FunctionalTests --no-restore --no-build` | Pass: 23/23 |
| Application/PostgreSQL functional tests | `dotnet test tests/Application.FunctionalTests --no-restore --no-build` | Pass: 23/23 |
| Infrastructure/PostgreSQL integration tests | `dotnet test tests/Infrastructure.IntegrationTests --no-restore --no-build` | Pass: 1/1 |
| EF model drift | `dotnet ef migrations has-pending-model-changes --no-build ...` | Pass: no model changes since latest migration |

Total executable evidence: **75 passed, 0 failed, 0 skipped**.

The database-backed evidence specifically proves:

- `InitialPlatform`, `IdentityP1`, `CapabilityAuthorization`, `AuditFoundation`, and
  `GuidEntityKeys` apply to the Aspire-provisioned database and match the committed model;
- applying the latest migration a second time is a no-op;
- a Web-host restart preserves inserted data, does not duplicate default role profiles, and leaves
  no pending migration;
- functional reset preserves `__EFMigrationsHistory`;
- readiness becomes healthy only after PostgreSQL is available;
- successful audit is atomic with its mutation, rollback does not leave a false success event,
  denied audit is minimized, and both EF and direct SQL mutation of an audit row are rejected;
- capability union, protected Owner, concurrent access changes, inactive-account rejection, and
  stale bearer invalidation execute against PostgreSQL.

The source review found no production `EnsureCreated`/`EnsureDeleted`, raw `MapIdentityApi`, wildcard
CORS policy, public audit mutation endpoint, sample business module, generic repository, speculative
cache, broker, or background job. Existing public identity routes remain `/api/Users/...`; this
checkpoint does not make a breaking change to them.

**Gate verdict:** green. Checkpoint 2.1 may create the first business entity and migration, subject
to the decisions below.

## 3. Locked Stage 2 decisions

| ID | Decision | Consequence |
|---|---|---|
| `S2-D01` | One P1 installation/database is one management scope. | `Property.NormalizedCode` is globally unique in the database. SaaS tenancy is not inferred. |
| `S2-D02` | Business code input is trimmed, the trimmed spelling is preserved for display, and comparison uses a separately persisted `ToUpperInvariant()` value. | Application and PostgreSQL use the same deterministic normalized value. No case-insensitive collation is required for correctness. |
| `S2-D03` | Codes accept printable Unicode, internal spaces, and punctuation; control characters are rejected. No narrower character pattern is invented in P1. | Existing Vietnamese/business naming needs are not silently constrained. Uniqueness still uses the normalized value. |
| `S2-D04` | All new entity IDs are GUID v7. | The first business migration follows the established Domain/Identity convention. |
| `S2-D05` | Money is a small value object containing a non-negative `long` VND amount. Other currencies are rejected in P1. | No floating-point/decimal currency ambiguity; a future currency field can extend the value object without changing P1 units. |
| `S2-D06` | Area is nullable `decimal(10,2)` and must be positive when present. | Maximum representable area is `99,999,999.99`; values are rounded only by explicit validation, never silently by persistence. |
| `S2-D07` | Room type is a required trimmed label on `Room`, not a separate entity. | No speculative RoomType lifecycle/table is added. |
| `S2-D08` | Every mutable MG-01 aggregate exposes required `uint Version`, mapped by Npgsql `IsRowVersion()` to PostgreSQL `xmin`. | Create/read responses return the version; update/lifecycle requests require it; stale writes map to `409 concurrency_conflict`. |
| `S2-D09` | New Stage 2 routes use lowercase plural resources below `/api/v1`. | Examples: `/api/v1/properties` and `/api/v1/rooms`. Existing Stage 1 `/api/Users` routes remain compatible and are not a naming template for new routes. |
| `S2-D10` | No Property hierarchy or Room DELETE endpoint is exposed. | Update corrects input; explicit deactivate/reactivate commands preserve identity and history. |
| `S2-D11` | `CreateProperty` requires `property.create` and global management scope, which in P1 is derived only from an active protected Owner assignment. | The request accepts no role/capability/scope claim and never grants implicit scope to a non-global creator. The handler refreshes authoritative actor access inside its transaction. |
| `S2-D12` | Per-user PropertyScope assignment requires `access.users.manage`. | `access.roles.manage` remains limited to Role and RolePermission definitions/mappings despite the broader wording of `WF-PERM-001`. |
| `S2-D13` | Property, Building, Floor, and Room business codes are immutable after creation in P1. | Update DTOs do not contain code. A future code-change workflow requires an explicit product decision and history policy. |
| `S2-D14` | Lifecycle success audit has a required minimized business reason and stable resource code snapshot; denial `ReasonCode` remains a separate machine value. | Inactive history stays understandable without storing request DTOs or entity graphs. |
| `S2-D15` | Availability is derived only from canonical Room status. Occupant count, Occupants, Contracts, and Meters are absent/null extension data until their owning modules exist. | Stage 2 does not persist fake counters or return empty collections as authoritative downstream facts. |
| `S2-D16` | List APIs use a default page size of 20 and maximum of 100 with stable normalized-code-plus-ID ordering. | Scope is applied before filter/count/page; clients cannot request an unbounded collection. |

`S2-D11` deliberately uses the protected Owner assignment only to recover the global-scope invariant.
All ordinary authorization remains capability-based and role names do not authorize use cases.

## 4. Technical field limits

Lengths are evaluated after trimming. Required text that becomes empty is invalid. Optional text
that becomes empty is stored as null. Application validation owns field-level errors; matching
database lengths/checks are the race/bypass defense.

| Field | Contract and persistence limit |
|---|---|
| Property/Building/Floor/Room code | 1–32 characters; persisted display and normalized forms both max 32 |
| Property/Building/Floor name | 1–200 characters |
| Property address | Optional, max 500 characters |
| Property description | Optional, max 2,000 characters |
| Room type label | 1–100 characters |
| Lifecycle business reason | 1–500 characters |
| Room area | Optional `decimal(10,2)`, greater than 0 |
| Room current rental amount | `long`, 0 through `Int64.MaxValue`, VND |
| Room capacity | `int`, minimum 1; no unsupported business maximum is invented |
| Floor display order | Optional non-negative `int` |
| Search text | Optional trimmed text, max 100 characters |
| Page number / size | Page >= 1; size 1–100; defaults 1 and 20 |

## 5. Public contract rules fixed before Checkpoint 2.1

- The first endpoint is `POST /api/v1/properties`. Its request has exactly `code`, `name`, optional
  `address`, and optional `description`. It does not accept ID, normalized code, status, version,
  audit metadata, role, capability, or scope.
- Its `201 Created` body has exactly `id`, `code`, `name`, `address`, `description`, `status`, and
  `version`. The `Location` header is `/api/v1/properties/{id}`; that detail route is implemented in
  Checkpoint 2.3. Nullable optional fields are returned as null rather than omitted.
- JSON follows the existing ASP.NET Core web defaults; public DTOs, not EF entities, define the
  request and response shape.
- Create returns `201 Created`; update/deactivate/reactivate returns `200 OK`.
- Command responses contain ID, display code, canonical lowercase status, and current version.
- Field/shape errors return `400`; missing capability returns `403`; missing and out-of-scope
  resources share `404`; duplicate/lifecycle/concurrency conflicts return stable `409` codes.
- Resource Property IDs are resolved from persisted relationships. A body `PropertyId` may select a
  parent during creation/filtering, but it is never trusted as authorization evidence.
- A check-then-write transaction must re-read the actor access snapshot and authoritative scope. If
  a whole-transaction retry is later justified, every attempt performs that refresh again.

Checkpoint 2.1's first business migration adds only `Properties` and its model metadata. The table has `uuid Id`
as its primary key; display/normalized code columns of length 32; name, optional address, and
optional description using the limits above; canonical `active`/`inactive` status with named check
constraints `CK_Properties_Status`, `CK_Properties_Code_NotBlank`, and
`CK_Properties_Name_NotBlank`; technical `Created`, `CreatedBy`, `LastModified`, and
`LastModifiedBy` columns; and explicit `uint Version` mapped to PostgreSQL `xmin`. The unique index
is named `UX_Properties_NormalizedCode`. It does not add Building, Floor, Room, PropertyScope, or
future-module placeholders. Property create audit uses the existing audit table and includes the
code as a minimized field change; the dedicated lifecycle reason/resource-reference schema change
is added before Checkpoint 2.4, when it gets its first required consumer.

The planned executable evidence for these decisions is maintained in
[`stage-2-traceability-checklist.md`](stage-2-traceability-checklist.md).
