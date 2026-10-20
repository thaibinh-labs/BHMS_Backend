# Stage 2 entry gate evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

Recorded on 2026-09-05; the routes and capability model described here are historical. No test rerun is claimed.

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
